@tool
extends EditorNode3DGizmoPlugin
## The rig: shapes to take hold of, always seen in front of the body. As in the rigs of Maya, Blender and Unreal there are few:
##   frames on hips, hands and feet are moved, and the limb follows; rings around chest and head turn them, and the back or the neck bends along;
##   the ring on the ground takes the whole body, the green ball at the tip of the weapon turns the fist.
## Whatever belongs to the one that was clicked comes with it: with a hand its elbow and shoulder, with the chest each part of the back.
## No joint of a man goes further than Data/Human.tres says, unless the movement has "free_joints" (human.gd).
## They have no place of their own but are always where the pose has the bones. So they change nothing unless they are pulled,
## and what they leave behind are turns of bones like any other. The game knows nothing of all this.

signal pulled(body: Skeleton3D, before: Array[Transform3D])

enum { END, BEND, TURN, TIP, MOVE, ALL }

const LEFT := Color(0.25, 0.6, 1.0)
const RIGHT := Color(1.0, 0.32, 0.28)
const MIDDLE := Color(1.0, 0.8, 0.2)
const WEAPON := Color(0.35, 1.0, 0.45)
const GROUND := Color(0.85, 0.6, 1.0)
const LONG := 0.5 # metres something has to reach to count as a weapon
const SLICES := 32
const LAYER := 24 # among the tools of the editor, so no camera of the game ever sees them
const HUMAN := "res://Data/Human.tres"
# How large a ring is, as a share of how tall the body is.
const RINGS := { "pelvis": 0.125, "spine": 0.09, "chest": 0.125, "neck": 0.045, "head": 0.06, "clavicle": 0.04, "thigh": 0.065, "upper": 0.055, "ball": 0.035, "wing": 0.06, "tail": 0.045, "jaw": 0.03 }
const NAMES := { "pelvis": "Hips", "spine": "Back", "chest": "Chest", "neck": "Neck", "head": "Head", "clavicle": "Shoulder", "upperarm": "Upper arm", "lowerarm": "Elbow", "hand": "Hand",
	"thigh": "Thigh", "calf": "Knee", "foot": "Foot", "ball": "Toes", "wing": "Wing", "tail": "Tail", "jaw": "Jaw", "index": "Index finger", "middle": "Middle finger", "ring": "Ring finger", "pinky": "Little finger", "thumb": "Thumb" }

var on := true
var everything := false # all handles at once, also those that only come with another one
var fingers := false
var hold_feet := true
var hold_hands := false
var both_hands := false
var flat := false # pulled in a view without depth: only within that view, see flat_views.gd
var tip_arm := false # the tip of the weapon takes the whole arm along, not only the wrist

var known := {} # skeleton: its handles
var tall := {} # skeleton: how tall it is
var hovered := -1
var chosen := -1 # the one that was clicked last, see precise.gd
## What is seen in place of the body, a doll with longer or shorter bones: the handles sit on that one. Null: the body itself.
var seen: Skeleton3D
var shown_for := 0 # the skeleton whose handles are seen
var ends := RegEx.create_from_string("(^|_)(hand|foot|end)(_[lr])?$")
var helpers := RegEx.create_from_string("^root$|_root$|_bend\\d$|_leaf|_grip$")
var details := RegEx.create_from_string("^(index|middle|ring|pinky|thumb)_")

# While something is pulled: how the body was before, and where every handle that is pulled wants to go.
var before: Array[Transform3D] = []
var before_global: Array[Transform3D] = []
var before_seen: Array[Transform3D] = []
var wanted := {}

var ring := TorusMesh.new()
var frame := _frame()
var ball := SphereMesh.new()
var looks := {}


func _init() -> void:
	ring.inner_radius = 0.93
	ring.outer_radius = 1.0
	ring.rings = SLICES
	ring.ring_segments = 8
	ball.radius = 1.0
	ball.height = 2.0
	ball.radial_segments = 20
	ball.rings = 10


## The edges of a cube, so that what is in it can still be seen.
static func _frame() -> ArrayMesh:
	var tool := SurfaceTool.new()
	var bar := BoxMesh.new()
	bar.size = Vector3(1.08, 0.08, 0.08)
	for axis in 3:
		var along := Basis(Vector3.UP, PI / 2) if axis == 2 else Basis(Vector3.BACK, PI / 2) if axis == 1 else Basis.IDENTITY
		for corner in 4:
			var off := Vector3.ZERO
			off[(axis + 1) % 3] = 0.5 if corner & 1 else -0.5
			off[(axis + 2) % 3] = 0.5 if corner & 2 else -0.5
			tool.append_from(bar, 0, Transform3D(along, off))
	return tool.commit()


func _get_gizmo_name() -> String:
	return "Animation rig"


func _get_priority() -> int:
	return 10


func _has_gizmo(node: Node3D) -> bool:
	return node is Skeleton3D


## The skeleton the movements of this scene move. Null: this is no scene of the desk.
static func body_of(root: Node) -> Skeleton3D:
	if root == null or not root.has_node("Animations") or not root.has_node("Model") or not root.scene_file_path.begins_with("res://Scenes/Animation/"):
		return null
	var found := root.get_node("Model").find_children("*", "Skeleton3D", true, false)
	return found[0] if found else null


func pulls(node: Object) -> bool:
	return on and node is Skeleton3D and node == body_of(EditorInterface.get_edited_scene_root())


## They are drawn here and not by the editor: what the editor draws shares its layer with the box around whatever is selected.
var grips := Node3D.new()

func _notification(what: int) -> void:
	if what == NOTIFICATION_PREDELETE and is_instance_valid(grips):
		grips.queue_free()


func forget() -> void:
	for grip: MeshInstance3D in grips.get_children():
		grip.hide()
	known.clear()
	tall.clear()
	hovered = -1
	chosen = -1


# ---------- what there is to pull ----------

func handles_of(body: Skeleton3D) -> Array:
	if known.has(body.get_instance_id()):
		return known[body.get_instance_id()]
	var all := []
	var there := _seen(body)
	var taken := {}
	var low := Vector3.INF
	var high := -Vector3.INF
	for bone in body.get_bone_count():
		var rest := there.get_bone_global_rest(bone).origin
		low = low.min(rest)
		high = high.max(rest)
		var lower := body.get_bone_parent(bone)
		var upper := body.get_bone_parent(lower) if lower >= 0 else -1
		if upper < 0 or not ends.search(body.get_bone_name(bone)):
			continue
		var limb := { upper = upper, lower = lower, end = bone }
		all.append({ kind = END, bone = bone, limb = limb })
		all.append({ kind = BEND, bone = lower, limb = limb })
		taken[bone] = true
		taken[lower] = true
	var hips := body.find_bone("pelvis")
	var size := high - low
	tall[body.get_instance_id()] = size.y if hips >= 0 else size[size.max_axis_index()] * 1.5
	for bone in body.get_bone_count():
		var name := body.get_bone_name(bone)
		if not taken.has(bone) and not helpers.search(name) and bone != hips: # these are moved and turned by their frame
			all.append({ kind = TURN, bone = bone, small = details.search(name) != null, along = _along(there, bone) })
	# The large rings: the turn is shared out among all that bends there.
	for shares: Dictionary in [{ "spine_01": 0.3, "spine_02": 0.35, "spine_03": 0.35 }, { "neck_01": 0.4, "Head": 0.6 }]:
		var bones := {}
		for name: String in shares:
			bones[body.find_bone(name)] = shares[name]
		if not bones.has(-1):
			all.append({ kind = TURN, bone = bones.keys()[-1], small = false, shares = bones, along = _along(there, bones.keys()[-1]) })
	var shared := all.any(func(handle: Dictionary) -> bool: return handle.has("shares"))
	if hips >= 0:
		all.append({ kind = MOVE, bone = hips })
		all.append({ kind = ALL, bone = hips })
	for hold: BoneAttachment3D in body.find_children("*", "BoneAttachment3D", false, false):
		var held := hold.get_node_or_null("Held") as Node3D
		var bone := body.find_bone(hold.bone_name)
		if held == null or bone < 0:
			continue
		var tip := held.transform * _tip_of(held)
		while helpers.search(body.get_bone_name(bone)) and body.get_bone_parent(bone) >= 0: # what holds it does not move by itself
			tip = body.get_bone_rest(bone) * tip
			bone = body.get_bone_parent(bone)
		if tip.length() < LONG:
			continue
		var handle := { kind = TIP, bone = bone, tip = tip, hold = hold }
		var limb := _limb_of(all, bone)
		if limb:
			handle.limb = limb
		all.append(handle)
	for handle: Dictionary in all:
		var x := there.get_bone_global_rest(handle.bone).origin.x
		handle.colour = WEAPON if handle.kind == TIP else GROUND if handle.kind == ALL else MIDDLE if absf(x) < 0.02 else LEFT if x > 0.0 else RIGHT
		handle.name = _name_of(body.get_bone_name(handle.bone), handle, x)
		handle.of = _part_of(body, all, handle)
		handle.main = handle.kind in [END, TIP, MOVE, ALL] or handle.has("shares") or handle.kind == TURN and not shared and handle.of == -1 and not handle.small
	known[body.get_instance_id()] = all
	return all


## The limb it belongs to, by its last bone. -1: the trunk. -2: nothing comes with it.
func _part_of(body: Skeleton3D, all: Array, handle: Dictionary) -> int:
	if handle.kind == ALL:
		return -2
	if handle.has("limb"):
		return handle.limb.end
	var up: int = handle.bone # toes and fingers
	while up >= 0:
		if _limb_of(all, up):
			return up
		up = body.get_bone_parent(up)
	for other: Dictionary in all: # shoulder and upper arm
		if other.kind == END and handle.kind == TURN and (handle.bone == other.limb.upper or handle.bone == body.get_bone_parent(other.limb.upper) and absf(body.get_bone_global_rest(handle.bone).origin.x) > 0.02):
			return other.bone
	return -1


func _name_of(bone: String, handle: Dictionary, x: float) -> String:
	if handle.kind == TIP:
		return "%s: tip" % handle.hold.name
	if handle.kind == ALL:
		return "Whole body"
	if handle.has("shares"):
		return "Head and neck" if handle.shares.size() == 2 else "Chest and back"
	var name := bone
	var small := bone.to_lower()
	var leg := RegEx.create_from_string("bein|leg|foot|thigh|calf|^front|^hind").search(small) != null
	if handle.kind == END:
		name = "Foot" if leg else "Hand"
	elif handle.kind == BEND:
		name = "Knee" if leg else "Elbow"
	elif "upper" in small:
		name = "Thigh" if leg else "Upper arm"
	else:
		for part: String in NAMES:
			if part in small:
				name = NAMES[part]
				break
	if handle.kind == MOVE:
		return name + ": move"
	return "%s%s  (%s)" % [name, "" if absf(x) < 0.02 else ", left" if x > 0.0 else ", right", bone]


## From this bone to the next, as the bone itself sees it.
func _along(body: Skeleton3D, bone: int) -> Vector3:
	var here := body.get_bone_global_rest(bone)
	var next := bone
	while true:
		var below := Array(body.get_bone_children(next)).filter(func(b: int) -> bool: return not helpers.search(body.get_bone_name(b)))
		if below.is_empty():
			break
		var trunk := below.filter(func(b: int) -> bool: return RegEx.create_from_string("spine|chest|neck|[Hh]ead").search(body.get_bone_name(b)) != null)
		next = trunk[0] if trunk else below[0]
		var way := body.get_bone_global_rest(next).origin - here.origin
		if way.length() > 0.02:
			return here.basis.orthonormalized().inverse() * way
	var above := body.get_bone_parent(bone)
	var on_from := here.origin - body.get_bone_global_rest(above).origin if above >= 0 else Vector3.UP * 0.1
	return here.basis.orthonormalized().inverse() * (on_from if on_from.length() > 0.02 else Vector3.UP * 0.1)


func _limb_of(all: Array, end: int) -> Dictionary:
	for handle: Dictionary in all:
		if handle.kind == END and handle.bone == end:
			return handle.limb
	return {}


## The far end of the longest side of what is held.
func _tip_of(held: Node3D) -> Vector3:
	var box := AABB()
	for mesh: MeshInstance3D in held.find_children("*", "MeshInstance3D", true, false) + ([held] if held is MeshInstance3D else []):
		var where := Transform3D.IDENTITY
		var node: Node = mesh
		while node != held:
			where = node.transform * where
			node = node.get_parent()
		var own := where * mesh.get_aabb()
		box = box.merge(own) if box.has_volume() else own
	var tip := Vector3.ZERO
	for axis in 3:
		for side: float in [box.position[axis], box.end[axis]]:
			if absf(side) > tip.length():
				tip = Vector3.ZERO
				tip[axis] = side
	return tip


func _is_there(handle: Dictionary) -> bool:
	if handle.kind == TIP:
		return is_instance_valid(handle.hold) and handle.hold.visible
	if handle.get("small", false):
		return fingers
	if handle.main or everything or not known.has(shown_for):
		return true
	var all: Array = known[shown_for]
	return chosen >= 0 and chosen < all.size() and all[chosen].of == handle.of


## Where a handle is, and around what it turns.
func where(body: Skeleton3D, handle: Dictionary) -> Transform3D:
	return _place(handle, _seen_pose(body, handle.bone))


func _seen(body: Skeleton3D) -> Skeleton3D:
	return seen if is_instance_valid(seen) and seen.get_bone_count() == body.get_bone_count() else body


func _seen_pose(body: Skeleton3D, bone: int) -> Transform3D:
	var there := _seen(body)
	if there == body:
		return body.get_bone_global_pose(bone)
	return body.global_transform.affine_inverse() * there.global_transform * there.get_bone_global_pose(bone)


## How far this has to go on the body for the doll to go one metre. A longer arm goes further with the same turns.
func _share(body: Skeleton3D, handle: Dictionary) -> float:
	var there := _seen(body)
	if there == body or handle.kind == TIP: # the weapon is as long as ever
		return 1.0
	if handle.has("limb"):
		return _long(body, handle.limb) / maxf(_long(there, handle.limb), 0.001)
	for other: Dictionary in handles_of(body): # hips: as with the legs
		if other.kind == END and not _is_hand(body, other.bone):
			return _long(body, other.limb) / maxf(_long(there, other.limb), 0.001)
	return 1.0


func _long(body: Skeleton3D, limb: Dictionary) -> float:
	return body.get_bone_rest(limb.lower).origin.length() + body.get_bone_rest(limb.end).origin.length()


func _place(handle: Dictionary, bone: Transform3D) -> Transform3D:
	var at := bone.orthonormalized()
	if handle.kind == TIP:
		at.origin = at * handle.tip
	elif handle.kind == ALL:
		at = Transform3D(Basis.IDENTITY, Vector3(at.origin.x, 0.0, at.origin.z))
	return at


## The shape that is seen: the unit mesh, put in its place.
func _shape(body: Skeleton3D, handle: Dictionary) -> Transform3D:
	var size: float = tall[body.get_instance_id()]
	var at := where(body, handle)
	match handle.kind:
		END:
			var large := minf(0.075 * size, 0.42 * _seen(body).get_bone_rest(handle.bone).origin.length()) # thin arms get small ones
			var on_to := _along(_seen(body), handle.bone)
			return at * Transform3D(Basis.from_scale(Vector3.ONE * large), on_to.limit_length(large * 0.5))
		MOVE: return at.scaled_local(Vector3(0.2, 0.09, 0.15) * size if handle.bone == body.find_bone("pelvis") and absf(body.get_bone_global_rest(handle.bone).basis.y.y) > 0.7 else Vector3.ONE * 0.12 * size)
		BEND: return at.scaled_local(Vector3.ONE * 0.017 * size)
		TIP: return at.scaled_local(Vector3.ONE * 0.02 * size)
		ALL: return at.scaled_local(Vector3.ONE * 0.24 * size)
	var name := body.get_bone_name(handle.bone).to_lower()
	var share := 0.008 if handle.small else 0.05
	for part: String in RINGS:
		if part in name and not handle.small:
			share = RINGS[part]
			break
	var along: Vector3 = handle.along
	if handle.has("shares"):
		var head: bool = handle.shares.size() == 2
		return at * Transform3D(Basis(_arc(Vector3.UP, along)).scaled_local(Vector3.ONE * (0.085 if head else 0.14) * size), along.normalized() * (0.07 if head else 0.045) * size)
	# Rings of limbs sit on the limb, those of the trunk where it bends.
	var off := along * (0.35 if absf(body.get_bone_global_rest(handle.bone).origin.x) > 0.02 else 0.0)
	return at * Transform3D(Basis(_arc(Vector3.UP, along)).scaled_local(Vector3.ONE * share * size), off)


func _mesh(handle: Dictionary) -> Mesh:
	match handle.kind:
		END, MOVE: return frame
		BEND, TIP: return ball
	return ball if handle.get("small", false) else ring


# ---------- what is seen and clicked ----------

func _redraw(gizmo: EditorNode3DGizmo) -> void:
	gizmo.clear()
	var body := gizmo.get_node_3d() as Skeleton3D
	if body != body_of(EditorInterface.get_edited_scene_root()):
		return
	for grip: MeshInstance3D in grips.get_children():
		grip.hide()
	if not pulls(body) or not body in EditorInterface.get_selection().get_selected_nodes():
		return
	grips.global_transform = body.global_transform
	var all := handles_of(body)
	shown_for = body.get_instance_id()
	for id in all.size():
		if _is_there(all[id]):
			var active := id == chosen or wanted.has(id)
			while grips.get_child_count() <= id:
				var made := MeshInstance3D.new()
				made.layers = 1 << LAYER
				made.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
				grips.add_child(made)
			var grip: MeshInstance3D = grips.get_child(id)
			grip.mesh = _mesh(all[id])
			grip.material_override = _look(Color.WHITE if active else all[id].colour.lightened(0.55) if id == hovered else all[id].colour)
			grip.transform = _shape(body, all[id])
			grip.show()


## Always in front, and shaded a little by itself, so a cube looks like one in any light.
func _look(colour: Color) -> ShaderMaterial:
	if looks.has(colour):
		return looks[colour]
	var shader: Shader
	if looks:
		shader = looks.values()[0].shader
	else:
		shader = Shader.new()
		shader.code = """shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, fog_disabled, shadows_disabled;
uniform vec4 colour : source_color;
void fragment() {
	ALBEDO = colour.rgb * (0.5 + 0.5 * clamp(dot(normalize(NORMAL), normalize(vec3(0.3, 0.8, 0.5))), 0.0, 1.0));
	ALPHA = 0.9;
}"""
	var look := ShaderMaterial.new()
	look.shader = shader
	look.render_priority = Material.RENDER_PRIORITY_MAX - 1
	look.set_shader_parameter("colour", colour)
	looks[colour] = look
	return look


## Which handle is under the pointer. -1: none. Cubes and balls go before rings, which are larger.
func pick(body: Skeleton3D, camera: Camera3D, point: Vector2) -> int:
	if not pulls(body):
		return -1
	var best := -1
	var least := 1.0
	var all := handles_of(body)
	for id in all.size():
		if not _is_there(all[id]):
			continue
		var off := INF
		var shape := body.global_transform * _shape(body, all[id])
		if camera.is_position_behind(shape.origin):
			continue
		if _mesh(all[id]) == ring:
			var last := camera.unproject_position(shape * Vector3.RIGHT)
			for i in range(1, SLICES + 1):
				var next := camera.unproject_position(shape * Vector3.RIGHT.rotated(Vector3.UP, TAU * i / SLICES))
				off = minf(off, Geometry2D.get_closest_point_to_segment(point, last, next).distance_to(point))
				last = next
			off /= 8.0 * EditorInterface.get_editor_scale()
		else:
			var middle := camera.unproject_position(shape.origin)
			var radius := camera.unproject_position(shape.origin + camera.global_basis.x * shape.basis.x.length() * (0.6 if _mesh(all[id]) == frame else 1.0)).distance_to(middle)
			off = middle.distance_to(point) / (radius + 4.0 * EditorInterface.get_editor_scale())
			if off < 1.0:
				off *= 0.5
		if off < least:
			least = off
			best = id
	return best


# ---------- straight with the pointer ----------

var held := -1
var held_view: Camera3D
var held_from: Vector2
var held_at: Vector3 # the spot that was taken hold of, as the body sees it
var held_start: Transform3D


func take(body: Skeleton3D, camera: Camera3D, point: Vector2, id: int) -> void:
	held = id
	held_view = camera
	held_from = point
	var handle: Dictionary = handles_of(body)[id]
	held_start = where(body, handle)
	var shape := _shape(body, handle)
	held_at = shape.origin
	if _mesh(handle) == ring and handle.kind == TURN:
		var least := INF
		for i in SLICES:
			var spot := shape * (Vector3.RIGHT.rotated(Vector3.UP, TAU * i / SLICES))
			var off := camera.unproject_position(body.global_transform * spot).distance_to(point)
			if off < least:
				least = off
				held_at = spot


## What was taken hold of stays under the pointer. turning: a cube is turned instead of moved.
func drag(body: Skeleton3D, point: Vector2, turning: bool) -> void:
	var handle: Dictionary = handles_of(body)[held]
	var to := held_start
	if flat and (turning or handle.kind == TURN or handle.kind == TIP and not (tip_arm and handle.has("limb"))):
		to.basis = Basis(_flat_turn(body, handle, point)) * to.basis
	elif turning or handle.kind == TURN and held_at.distance_to(held_start.origin) < 0.005:
		var by := (point - held_from) * 0.5
		var inside := body.global_basis.orthonormalized().inverse() * held_view.global_basis.orthonormalized()
		to.basis = Basis(inside.y.normalized(), deg_to_rad(by.x)) * Basis(inside.x.normalized(), deg_to_rad(by.y)) * to.basis
	else:
		var level: bool = handle.kind == ALL and absf(held_view.global_basis.z.y) > 0.15
		var plane := Plane(body.global_basis.y.normalized() if level else held_view.global_basis.z, body.global_transform * held_at)
		var from: Variant = plane.intersects_ray(held_view.project_ray_origin(held_from), held_view.project_ray_normal(held_from))
		var now: Variant = plane.intersects_ray(held_view.project_ray_origin(point), held_view.project_ray_normal(point))
		if from == null or now == null:
			return
		var way: Vector3 = body.global_basis.inverse() * (now - from)
		if handle.kind == TURN:
			to.basis = Basis(_arc(held_at - to.origin, held_at + way - to.origin)) * to.basis
		else:
			if handle.kind == ALL:
				way.y = 0.0
			to.origin += way
	pull(body, held, to)


## Like a hand of a clock: around the line of sight, through the joint it hangs on.
func _flat_turn(body: Skeleton3D, handle: Dictionary, point: Vector2) -> Quaternion:
	var joint := before_seen[handle.bone].origin if before_seen else _seen_pose(body, handle.bone).origin
	var middle := held_view.unproject_position(body.global_transform * (joint if handle.kind == TIP else held_start.origin))
	var lever := held_from - middle
	var least := 30.0 * EditorInterface.get_editor_scale()
	if lever.length() < least: # taken hold of right at the joint: as if it were by the far end of the bone
		var on_to := Vector3.UP * 0.1
		if handle.has("along"):
			on_to = held_start.basis * handle.along
		lever = held_view.unproject_position(body.global_transform * (held_start.origin + on_to)) - held_view.unproject_position(body.global_transform * held_start.origin)
		lever = (lever.normalized() if lever.length() > 2.0 else Vector2.UP) * least * 2.0
	var sight := body.global_basis.orthonormalized().inverse() * held_view.global_basis.z.normalized()
	return Quaternion(sight.normalized(), -lever.angle_to(lever + point - held_from))


func let_go(body: Skeleton3D, cancel: bool) -> void:
	held = -1
	finish(body, cancel)


# ---------- pulling ----------

func pull(body: Skeleton3D, id: int, to: Transform3D) -> void:
	if before.is_empty():
		for bone in body.get_bone_count():
			before.append(body.get_bone_pose(bone))
			before_global.append(body.get_bone_global_pose(bone))
			before_seen.append(_seen_pose(body, bone))
	var handle: Dictionary = handles_of(body)[id]
	var was := _where_before(handle)
	var shown := _place(handle, before_seen[handle.bone])
	wanted[id] = Transform3D(to.basis * shown.basis.inverse() * was.basis, was.origin + (to.origin - shown.origin) * _share(body, handle)).orthonormalized()
	put(body, before)
	_pull(body)


func finish(body: Skeleton3D, cancel: bool) -> void:
	if before.is_empty():
		return
	if cancel:
		put(body, before)
	var was := before.duplicate()
	before.clear()
	before_global.clear()
	before_seen.clear()
	wanted.clear()
	swung.clear()
	if not cancel:
		pulled.emit(body, was)
	body.update_gizmos()


func put(body: Skeleton3D, pose: Array[Transform3D]) -> void:
	for bone in pose.size():
		body.set_bone_pose_position(bone, pose[bone].origin)
		body.set_bone_pose_rotation(bone, pose[bone].basis.get_rotation_quaternion())


## From the pose before, all that is pulled at once: first what is only turned, then the limbs, which have to arrive somewhere.
func _pull(body: Skeleton3D) -> void:
	var all := handles_of(body)
	var turned := {}
	var busy := {} # ends of limbs somebody pulls
	var whole := false
	for id: int in wanted:
		var handle: Dictionary = all[id]
		var was := _where_before(handle)
		var to: Transform3D = wanted[id]
		var by := (to.basis * was.basis.inverse()).get_rotation_quaternion()
		if handle.has("limb"):
			busy[handle.limb.end] = true
		match handle.kind:
			TURN when handle.has("shares"):
				for bone: int in handle.shares:
					turned[bone] = Quaternion.IDENTITY.slerp(by, handle.shares[bone])
			TURN: turned[handle.bone] = by
			TIP:
				if not handle.has("limb"): # carried in the jaws
					turned[handle.bone] = _arc(was.origin - before_global[handle.bone].origin, to.origin - before_global[handle.bone].origin) * by
			MOVE: turned[handle.bone] = to
			ALL:
				turned[handle.bone] = to * was.affine_inverse() * before_global[handle.bone].orthonormalized()
				whole = true
			BEND:
				if by.get_angle() > 0.0005:
					turned[handle.bone] = by
	for bone in body.get_bone_count(): # the ones above come first
		if not turned.has(bone):
			continue
		if turned[bone] is Transform3D:
			body.set_bone_pose_position(bone, _above(body, bone).affine_inverse() * turned[bone].origin)
			_turn_to(body, bone, turned[bone].basis.get_rotation_quaternion())
		else:
			_turn_to(body, bone, turned[bone] * body.get_bone_global_pose(bone).basis.get_rotation_quaternion())
		_hold_back(body, bone)

	for id: int in wanted: # who reaches for something too far away leans towards it
		if all[id].kind == END and _is_hand(body, all[id].bone) and not whole:
			if _lean(body, all[id].limb, wanted[id].origin):
				turned[-1] = Quaternion.IDENTITY # so what is held stays

	if turned and not whole:
		for handle: Dictionary in all:
			if handle.kind != END or busy.has(handle.bone) or turned.has(handle.limb.upper):
				continue
			if hold_hands if _is_hand(body, handle.bone) else hold_feet:
				_reach(body, handle.limb, before_global[handle.bone])
				_settle(body, handle.limb, before_global[handle.bone])

	for id: int in wanted:
		var handle: Dictionary = all[id]
		if not handle.has("limb"):
			continue
		var to: Transform3D = wanted[id]
		var was := _where_before(handle)
		var end: int = handle.limb.end
		match handle.kind:
			END:
				_reach(body, handle.limb, to)
				_settle(body, handle.limb, to)
			BEND:
				if to.origin.distance_to(was.origin) > 0.0005:
					var stays := body.get_bone_global_pose(end)
					_bend(body, handle.limb, to.origin)
					_settle(body, handle.limb, stays)
			TIP when tip_arm:
				_carry(body, handle.limb, was.origin, to.origin, (to.basis * was.basis.inverse()).get_rotation_quaternion())
			TIP:
				var turn := _arc(was.origin - before_global[end].origin, to.origin - before_global[end].origin) * (to.basis * was.basis.inverse()).get_rotation_quaternion()
				_turn_to(body, end, turn * body.get_bone_global_pose(end).basis.get_rotation_quaternion())
				_settle(body, handle.limb, body.get_bone_global_pose(end))
		if both_hands and handle.kind != BEND:
			var other := _other_hand(body, all, end)
			if other and not busy.has(other.end):
				_reach(body, other, body.get_bone_global_pose(end) * before_global[end].affine_inverse() * before_global[other.end])
				_settle(body, other, body.get_bone_global_pose(end) * before_global[end].affine_inverse() * before_global[other.end])


func _where_before(handle: Dictionary) -> Transform3D:
	return _place(handle, before_global[handle.bone])


func _is_hand(body: Skeleton3D, bone: int) -> bool:
	var name := body.get_bone_name(bone)
	return "hand" in name or name.begins_with("arm")


## The one that holds the same weapon from the other side.
func _other_hand(body: Skeleton3D, all: Array, end: int) -> Dictionary:
	var name := body.get_bone_name(end)
	if not _is_hand(body, end) or not (name.ends_with("_r") or name.ends_with("_l")):
		return {}
	return _limb_of(all, body.find_bone(name.left(-1) + ("l" if name.ends_with("r") else "r")))


func _above(body: Skeleton3D, bone: int) -> Transform3D:
	var parent := body.get_bone_parent(bone)
	return body.get_bone_global_pose(parent) if parent >= 0 else Transform3D.IDENTITY


func _turn_to(body: Skeleton3D, bone: int, turn: Quaternion) -> void:
	body.set_bone_pose_rotation(bone, (_above(body, bone).basis.get_rotation_quaternion().inverse() * turn).normalized())


func _turn_by(body: Skeleton3D, bone: int, by: Quaternion) -> void:
	_turn_to(body, bone, by * body.get_bone_global_pose(bone).basis.get_rotation_quaternion())


## The shortest turn from one direction to another.
static func _arc(from: Vector3, to: Vector3) -> Quaternion:
	if from.length_squared() < 1e-10 or to.length_squared() < 1e-10:
		return Quaternion.IDENTITY
	from = from.normalized()
	to = to.normalized()
	if from.dot(to) < -0.99999:
		return Quaternion(from.cross(Vector3.UP if absf(from.y) < 0.9 else Vector3.RIGHT).normalized(), PI)
	return Quaternion(from, to)


## The limb goes there, elbow or knee stay on the side they are on, and the end keeps the turn it is given.
func _reach(body: Skeleton3D, limb: Dictionary, to: Transform3D) -> void:
	var a := body.get_bone_global_pose(limb.upper).origin
	var b := body.get_bone_global_pose(limb.lower).origin
	var c := body.get_bone_global_pose(limb.end).origin
	var side := _side(body, limb)
	var swing := _arc(c - a, to.origin - a)
	_turn_by(body, limb.upper, swing)
	side = swing * side
	var first := a.distance_to(b)
	var second := b.distance_to(c)
	var way := (to.origin - a).normalized()
	var limits := _limits(body)
	var near := absf(first - second) + 0.001
	if limits: # nobody folds an elbow or a knee shut, but one that is already stays so
		var bent := deg_to_rad(limits.elbow_bend if _is_hand(body, limb.end) else limits.knee_bend)
		near = minf(sqrt(first * first + second * second + 2.0 * first * second * cos(bent)), maxf(before_global[limb.upper].origin.distance_to(before_global[limb.end].origin), near))
	var far := clampf(a.distance_to(to.origin), near, (first + second) * 0.9995)
	var along := (first * first + far * far - second * second) / (2.0 * far)
	var elbow := a + way * along + side * sqrt(maxf(first * first - along * along, 0.0))
	_turn_by(body, limb.upper, _arc(body.get_bone_global_pose(limb.lower).origin - a, elbow - a))
	elbow = body.get_bone_global_pose(limb.lower).origin
	_turn_by(body, limb.lower, _arc(body.get_bone_global_pose(limb.end).origin - elbow, a + way * far - elbow))
	_turn_to(body, limb.end, to.basis.get_rotation_quaternion())


## The tip of what the hand holds goes there: the arm swings around the shoulder with all it holds, the elbow makes it longer or shorter,
## and only where that is not enough the wrist turns as well.
func _carry(body: Skeleton3D, limb: Dictionary, tip: Vector3, to: Vector3, by: Quaternion) -> void:
	var a := body.get_bone_global_pose(limb.upper).origin
	var hand := body.get_bone_global_pose(limb.end)
	var out := before_global[limb.end].affine_inverse() * tip # as the hand sees it
	var turn := (by * _arc(hand * out - a, to - a) * hand.basis.get_rotation_quaternion()).normalized()
	for i in 6:
		_reach(body, limb, Transform3D(Basis(turn), to - turn * out))
		hand = body.get_bone_global_pose(limb.end)
		if (hand.origin + turn * out).distance_to(to) < 0.0005:
			return
		turn = (_arc(turn * out, to - hand.origin) * turn).normalized()
	_turn_to(body, limb.end, turn)
	_settle(body, limb, Transform3D(Basis(turn), body.get_bone_global_pose(limb.end).origin))


# ---------- what a man can do ----------

var human: Resource
var free := false # the movement that is open wants no limits
var swung := {} # by the end of a limb: how far its elbow or knee has swung aside since something is pulled, and what the limb was last

const SWING := 20.0 # degrees it may go on with each move of the pointer, so it never flips over

## Null: this body, or this movement, has no limits.
func _limits(body: Skeleton3D) -> Resource:
	if free or body.owner == null or body.owner.scene_file_path != "res://Art/Hero/Models/Hero.glb":
		return null
	if human == null and ResourceLoader.exists(HUMAN):
		human = load(HUMAN)
	return human


func _local(pose: Transform3D) -> Quaternion:
	return pose.basis.get_rotation_quaternion()


## A bone that was turned by itself: no further than it goes, or than it was already.
func _hold_back(body: Skeleton3D, bone: int) -> void:
	var limits := _limits(body)
	if limits == null:
		return
	var parts: Dictionary = limits.parts(body)
	if parts.trunk.has(bone):
		var it: Dictionary = parts.trunk[bone]
		var now: Vector3 = limits.state_of(it, body.get_bone_pose_rotation(bone))
		var good: Vector3 = limits.within_one(it, now, [limits.state_of(it, _local(before[bone]))])
		if not good.is_equal_approx(now):
			body.set_bone_pose_rotation(bone, limits.turn_of(it, good))
		return
	for limb: Dictionary in parts.limbs.values():
		if bone in limb.bones:
			_clamp(body, limits, limb)


func _was(limits: Resource, limb: Dictionary) -> PackedFloat32Array:
	return limits.state(limb, limb.bones.map(func(b: int) -> Quaternion: return _local(before[b])))


func _clamp(body: Skeleton3D, limits: Resource, limb: Dictionary) -> void:
	var was := _was(limits, limb)
	var now: PackedFloat32Array = limits.state(limb, limb.bones.map(func(b: int) -> Quaternion: return body.get_bone_pose_rotation(b)), was)
	_put_within(body, limits, limb, now, was)


func _put_within(body: Skeleton3D, limits: Resource, limb: Dictionary, now: PackedFloat32Array, was: PackedFloat32Array) -> void:
	var good: PackedFloat32Array = limits.within(limb, now, [was])
	if good == now:
		return
	var turns: Array = limits.turns_of(limb, good)
	for i in 3:
		body.set_bone_pose_rotation(limb.bones[i], turns[i])


## The limb has reached its place. If shoulder or wrist would have to go further than they can, the elbow swings aside as it does with a man,
## and only what is still too far then is not done.
func _settle(body: Skeleton3D, limb: Dictionary, to: Transform3D) -> void:
	var limits := _limits(body)
	var it: Dictionary = limits.limb_of(body, limb.end) if limits else {}
	if it.is_empty():
		return
	var was := _was(limits, it)
	var above := _above(body, limb.upper).basis.get_rotation_quaternion()
	var upper := body.get_bone_global_pose(limb.upper)
	var lower := body.get_bone_pose_rotation(limb.lower)
	var hand := to.basis.get_rotation_quaternion()
	var way := (body.get_bone_global_pose(limb.end).origin - upper.origin).normalized()
	var turn := upper.basis.get_rotation_quaternion()
	var known_from: Array = swung.get(limb.end, [])
	var last: PackedFloat32Array = known_from[1] if known_from else was
	var state := func(angle: float) -> PackedFloat32Array:
		var one := Quaternion(way, deg_to_rad(angle)) * turn
		return limits.follow(limits.state(it, [above.inverse() * one, lower, (one * lower).inverse() * hand], last), last)
	var cost := func(angle: float) -> float:
		var now: PackedFloat32Array = state.call(angle)
		var sum := angle * angle * 0.01
		var off: PackedFloat32Array = limits.outside(it, now, [was])
		for i in off.size(): # the first two would take the hand away from where it is pulled, the others only turn it
			sum += off[i] * off[i] * (10.0 if i < 2 else 1.0)
		return sum
	var best: float = known_from[0] if known_from else 0.0
	var least: float = cost.call(best)
	if least > 0.01:
		var start := best
		if known_from == []: # the first move, or the only one, when a number was typed
			for i in range(-12, 13):
				var now: float = cost.call(i * 10.0)
				if now < least:
					least = now
					best = i * 10.0
		else:
			for i: float in [-1.0, -0.5, 0.5, 1.0]:
				var now: float = cost.call(start + i * SWING)
				if now < least:
					least = now
					best = start + i * SWING
		var step := 5.0
		while step > 0.05:
			for side: float in [-step, step]:
				var now: float = cost.call(best + side)
				if now < least:
					least = now
					best += side
					break
			step *= 0.5
		if known_from and least > 60.0: # no good on this side: step by step to the other one, if it is better there
			var other := best
			var there := least * 0.5
			for i in range(-18, 19):
				var now: float = cost.call(i * 10.0)
				if now < there:
					there = now
					other = i * 10.0
			if other != best:
				best = move_toward(start, other, SWING)
		_turn_to(body, limb.upper, Quaternion(way, deg_to_rad(best)) * turn)
	_turn_to(body, limb.end, hand)
	var now: PackedFloat32Array = state.call(best)
	swung[limb.end] = [best, now]
	_put_within(body, limits, it, now, was)


## First the shoulder goes along, then the back. False: it did not have to.
func _lean(body: Skeleton3D, limb: Dictionary, to: Vector3) -> bool:
	if _limits(body) == null:
		return false
	var any := false
	var long := _long(body, limb) * 0.985
	var bones: Array[int] = [body.get_bone_parent(limb.upper)]
	for name in ["spine_03", "spine_02", "spine_01"]:
		bones.append(body.find_bone(name))
	for bone in bones:
		if bone < 0:
			continue
		var shoulder := body.get_bone_global_pose(limb.upper).origin
		var off := to - shoulder
		var lacks := off.length() - long
		if lacks <= 0.0:
			break
		any = true
		var pivot := body.get_bone_global_pose(bone).origin
		_turn_by(body, bone, _arc(shoulder - pivot, shoulder + off.normalized() * lacks - pivot))
		_hold_back(body, bone)
	return any


## Elbow or knee point there. The end stays where it is.
func _bend(body: Skeleton3D, limb: Dictionary, to: Vector3) -> void:
	var a := body.get_bone_global_pose(limb.upper).origin
	var end := body.get_bone_global_pose(limb.end)
	var way := (end.origin - a).normalized()
	var goal := (to - a).slide(way)
	if goal.length() < 0.001:
		return
	var angle := _side(body, limb).signed_angle_to(goal.normalized(), way)
	_turn_by(body, limb.upper, Quaternion(way, angle))
	_reach(body, limb, end)


## Which way the limb is bent. A straight one: the way it would, knees ahead and elbows back.
func _side(body: Skeleton3D, limb: Dictionary) -> Vector3:
	var upper := body.get_bone_global_pose(limb.upper)
	var way := (body.get_bone_global_pose(limb.end).origin - upper.origin).normalized()
	var off := (body.get_bone_global_pose(limb.lower).origin - upper.origin).slide(way)
	if off.length() < 0.004:
		var turned := upper.basis.get_rotation_quaternion() * body.get_bone_global_rest(limb.upper).basis.get_rotation_quaternion().inverse()
		off = (turned * (Vector3.FORWARD if _is_hand(body, limb.end) else Vector3.BACK)).slide(way)
		if off.length() < 0.01:
			off = way.cross(Vector3.RIGHT if absf(way.x) < 0.9 else Vector3.UP)
	return off.normalized()
