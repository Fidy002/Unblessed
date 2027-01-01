@tool
extends SubViewport
## Takes small pictures of poses, in a world of its own: nothing of it is seen in the scene, and the body there does not move.

const SIDE := 132

var body: Skeleton3D
var doll: Node3D # see DollView.cs
var eye := Camera3D.new()
var busy := false # one picture at a time


func _init() -> void:
	size = Vector2i(SIDE, SIDE) * 2
	own_world_3d = true
	transparent_bg = true
	msaa_3d = Viewport.MSAA_4X
	render_target_update_mode = SubViewport.UPDATE_DISABLED
	eye.projection = Camera3D.PROJECTION_ORTHOGONAL
	var around := Environment.new()
	around.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	around.ambient_light_color = Color.WHITE
	around.ambient_light_energy = 0.45
	eye.environment = around
	add_child(eye)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-40, 160, 0)
	sun.light_energy = 0.9
	add_child(sun)


## The same body as in the scene, or the doll that stands in for it there.
func dress(of: Skeleton3D, plays: AnimationPlayer, model: Node3D, view: Node3D, weapon: String) -> void:
	if view and of.owner != null and of.owner.scene_file_path.ends_with("/Hero.glb"):
		body = Skeleton3D.new()
		for bone in of.get_bone_count():
			body.add_bone(of.get_bone_name(bone))
		for bone in of.get_bone_count():
			body.set_bone_parent(bone, of.get_bone_parent(bone))
			body.set_bone_rest(bone, of.get_bone_rest(bone))
		add_child(body)
		doll = view.get_script().new()
		add_child(doll)
		doll.Follow(body, plays, true)
		doll.ShowHits(false)
		doll.Wear("Mannequin")
		doll.White(true)
		doll.Hold(weapon)
	else:
		var copy := model.duplicate() as Node3D
		add_child(copy)
		copy.transform = Transform3D.IDENTITY
		body = copy.find_children("*", "Skeleton3D", true, false)[0]


func _exit_tree() -> void:
	if is_instance_valid(doll):
		doll.Leave()


## A little from his right, where the weapon is.
func take(pose: Resource) -> Image:
	while busy:
		await get_tree().process_frame
	busy = true
	pose.put(body)
	var low := Vector3.INF
	var high := -Vector3.INF
	for bone in body.get_bone_count():
		var at := body.global_transform * body.get_bone_global_pose(bone).origin
		low = low.min(at)
		high = high.max(at)
	var tall := 0.0
	for bone in body.get_bone_count():
		tall = maxf(tall, body.get_bone_global_rest(bone).origin.length() * body.global_basis.get_scale().y)
	eye.size = maxf((high - low).length(), tall) * 1.25
	eye.far = eye.size * 10.0
	eye.look_at_from_position((low + high) * 0.5 + Vector3(-0.75, 0.25, 1.0).normalized() * eye.size * 3.0, (low + high) * 0.5)
	await get_tree().process_frame # the doll and its weapon follow
	await get_tree().process_frame
	render_target_update_mode = SubViewport.UPDATE_ONCE
	await RenderingServer.frame_post_draw
	var picture := get_texture().get_image()
	busy = false
	if picture:
		picture.resize(SIDE, SIDE, Image.INTERPOLATE_LANCZOS)
	return picture
