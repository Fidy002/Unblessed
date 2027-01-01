@tool
extends RefCounted
## Arrows, squares and rings around the handle that was clicked last, all at once and always as large on the screen.
##   An arrow moves it along one axis, a square along two, a ring turns it around one. Moving never turns it, turning never moves it.
##   Shift: ten times as fine. Ctrl: in steps, with Shift in small ones.
## The arrows of the editor itself cannot do that: they are either for the whole skeleton or let go of a handle that has another one before it.

const Handles := preload("handles.gd")

enum { NONE, ARROW, SQUARE, RING }

const COLOURS := [Color(1.0, 0.25, 0.35), Color(0.55, 0.9, 0.15), Color(0.25, 0.6, 1.0)]
const FROM := 20.0 # pixels, before that lies the handle itself
const FAR := 105.0
const ROUND := 72.0
const SQUARES := Vector2(34, 52)
const CORNERS := 64
const FINE := 0.1
const STEPS := { ARROW: [0.05, 0.01], SQUARE: [0.05, 0.01], RING: [15.0, 1.0] } # metres and degrees with Ctrl, and with Shift as well

var handles: Handles
var chosen := -1
var globally := true # axes of the room, not those of the bone

var over := [NONE, 0] # what the pointer is on, and which axis
var held := [NONE, 0]
var start: Transform3D # of the handle, in the room
var axes: Basis
var amount := Vector2.ZERO # metres along the axis or the two, or degrees
var last: Variant = null # where the pointer was on that axis, plane or ring


func _init(of: Handles) -> void:
	handles = of


func moves(handle: Dictionary) -> bool:
	return handle.kind != Handles.TURN


func turns(handle: Dictionary) -> bool:
	return handle.kind != Handles.BEND and handle.kind != Handles.TIP


func is_there(body: Skeleton3D) -> bool:
	return handles.pulls(body) and chosen >= 0 and chosen < handles.handles_of(body).size() and handles._is_there(handles.handles_of(body)[chosen])


## In the room.
func now(body: Skeleton3D) -> Transform3D:
	return body.global_transform.orthonormalized() * _scaled(body, handles.where(body, handles.handles_of(body)[chosen]))


## A body may be larger than its skeleton.
func _scaled(body: Skeleton3D, at: Transform3D) -> Transform3D:
	return Transform3D(at.basis, at.origin * body.global_basis.get_scale())


func put(body: Skeleton3D, to: Transform3D) -> void:
	var at := body.global_transform.orthonormalized().affine_inverse() * to
	handles.pull(body, chosen, Transform3D(at.basis, at.origin / body.global_basis.get_scale()))


func _axes(body: Skeleton3D) -> Basis:
	return body.global_basis.orthonormalized() if handles.flat else Basis.IDENTITY if globally else now(body).basis.orthonormalized()


# ---------- what is where on the screen ----------

## Metres that are one pixel wide there. 0: behind the camera.
func _pixel(camera: Camera3D, at: Vector3) -> float:
	if camera.is_position_behind(at):
		return 0.0
	var wide := camera.unproject_position(at).distance_to(camera.unproject_position(at + camera.global_basis.x.normalized()))
	return EditorInterface.get_editor_scale() / wide if wide > 0.0 else 0.0


## All that there is to take hold of: [what, axis, points on the screen, for a ring also whether each is on the near side].
func _parts(body: Skeleton3D, camera: Camera3D) -> Array:
	var all := []
	var handle: Dictionary = handles.handles_of(body)[chosen]
	var turning: bool = held[0] == RING
	var here := now(body)
	var by := axes if held[0] != NONE else _axes(body)
	var unit := _pixel(camera, here.origin)
	if unit <= 0.0:
		return all
	var towards := (camera.global_position - here.origin).normalized() if camera.projection == Camera3D.PROJECTION_PERSPECTIVE else camera.global_basis.z.normalized()
	for axis in 3:
		var way: Vector3 = by[axis]
		var ahead := absf(way.dot(towards)) > 0.7 # along the line of sight
		if turns(handle) and (ahead or not handles.flat):
			var side := by[(axis + 1) % 3]
			var points := PackedVector2Array()
			var near := []
			for i in CORNERS + 1:
				var spoke := side.rotated(way, TAU * i / CORNERS)
				points.append(camera.unproject_position(here.origin + spoke * ROUND * unit))
				near.append(spoke.dot(towards) > -0.02)
			all.append([RING, axis, points, near])
		if moves(handle):
			var one := by[(axis + 1) % 3]
			var other := by[(axis + 2) % 3]
			if absf(way.dot(towards)) > 0.2 and (ahead or not handles.flat): # or else it is seen from the edge
				var points := PackedVector2Array()
				for corner: Vector2 in [Vector2(SQUARES.x, SQUARES.x), Vector2(SQUARES.y, SQUARES.x), Vector2(SQUARES.y, SQUARES.y), Vector2(SQUARES.x, SQUARES.y)]:
					points.append(camera.unproject_position(here.origin + (one * corner.x + other * corner.y) * unit))
				all.append([SQUARE, axis, points])
			if absf(way.dot(towards)) < 0.97:
				all.append([ARROW, axis, PackedVector2Array([camera.unproject_position(here.origin + way * FROM * unit), camera.unproject_position(here.origin + way * FAR * unit)])])
	if turning:
		return all.filter(func(part: Array) -> bool: return part[0] == RING)
	return all


func pick(body: Skeleton3D, camera: Camera3D, point: Vector2) -> Array:
	var best := [NONE, 0]
	if not is_there(body):
		return best
	var least := 8.0 * EditorInterface.get_editor_scale()
	for part: Array in _parts(body, camera):
		var points: PackedVector2Array = part[2]
		var off := INF
		match part[0]:
			ARROW:
				off = Geometry2D.get_closest_point_to_segment(point, points[0], points[1]).distance_to(point)
				if point.distance_to(points[1]) < 14.0 * EditorInterface.get_editor_scale(): # its head
					off = minf(off, 1.0)
			SQUARE:
				off = 0.0 if Geometry2D.is_point_in_polygon(point, points) else INF
			RING:
				for i in range(1, points.size()):
					if part[3][i]:
						off = minf(off, Geometry2D.get_closest_point_to_segment(point, points[i - 1], points[i]).distance_to(point))
				off += 1.0
		if off < least:
			least = off
			best = [part[0], part[1]]
	return best


func draw(over_view: Control, body: Skeleton3D, camera: Camera3D) -> void:
	if not is_there(body):
		return
	var scale := EditorInterface.get_editor_scale()
	for part: Array in _parts(body, camera):
		var points: PackedVector2Array = part[2]
		var active: bool = [part[0], part[1]] == (held if held[0] != NONE else over)
		var colour: Color = Color(1.0, 0.95, 0.5) if active else COLOURS[part[1]]
		if held[0] != NONE and not active:
			colour.a = 0.25
		match part[0]:
			RING:
				for i in range(1, points.size()):
					over_view.draw_line(points[i - 1], points[i], colour if part[3][i] else Color(colour, colour.a * 0.22), (3.5 if active else 2.5) * scale if part[3][i] else scale, true)
			SQUARE:
				over_view.draw_colored_polygon(points, Color(colour, colour.a * 0.55))
				over_view.draw_polyline(points + PackedVector2Array([points[0]]), colour, 1.5 * scale, true)
			ARROW:
				over_view.draw_line(points[0], points[1], colour, (3.5 if active else 2.5) * scale, true)
				var way := (points[1] - points[0]).normalized()
				var side := way.orthogonal() * 7.0 * scale
				over_view.draw_colored_polygon(PackedVector2Array([points[1] + way * 12.0 * scale, points[1] + side - way * 6.0 * scale, points[1] - side - way * 6.0 * scale]), colour)
	if held[0] != NONE:
		var font := over_view.get_theme_default_font()
		var size := over_view.get_theme_default_font_size()
		var steps := _snapped()
		var says := "%.1f°" % steps.x if held[0] == RING else "%s %+.3f m" % ["XYZ"[held[1]], steps.x] if held[0] == ARROW else "%s %+.3f m   %s %+.3f m" % ["XYZ"[(held[1] + 1) % 3], steps.x, "XYZ"[(held[1] + 2) % 3], steps.y]
		var at := camera.unproject_position(now(body).origin) + Vector2(-60, FAR + 40) * scale
		over_view.draw_rect(Rect2(at + Vector2(-6, -font.get_ascent(size) - 3), font.get_string_size(says, HORIZONTAL_ALIGNMENT_LEFT, -1, size) + Vector2(12, 6)), Color(0, 0, 0, 0.7))
		over_view.draw_string(font, at, says, HORIZONTAL_ALIGNMENT_LEFT, -1, size)


# ---------- pulling ----------

func take(body: Skeleton3D, camera: Camera3D, point: Vector2) -> bool:
	var what := pick(body, camera, point)
	if what[0] == NONE:
		return false
	start = now(body)
	axes = _axes(body)
	held = what
	amount = Vector2.ZERO
	last = _spot(camera, point)
	return true


func drag(body: Skeleton3D, camera: Camera3D, point: Vector2, fine: bool, steps: bool) -> void:
	var spot: Variant = _spot(camera, point)
	if spot == null or last == null:
		last = spot if spot != null else last
		return
	var by: Vector2 = spot - last
	if held[0] == RING:
		by.x = wrapf(by.x, -180.0, 180.0)
	last = spot
	amount += by * (FINE if fine else 1.0)
	stepping = STEPS[held[0]][1 if fine else 0] if steps else 0.0
	var way := _snapped()
	var to := start
	match held[0]:
		ARROW: to.origin += axes[held[1]] * way.x
		SQUARE: to.origin += axes[(held[1] + 1) % 3] * way.x + axes[(held[1] + 2) % 3] * way.y
		RING: to.basis = Basis(axes[held[1]].normalized(), deg_to_rad(way.x)) * start.basis
	put(body, to)


func let_go(body: Skeleton3D, cancel: bool) -> void:
	held = [NONE, 0]
	stepping = 0.0
	handles.finish(body, cancel)


var stepping := 0.0

func _snapped() -> Vector2:
	return amount if stepping == 0.0 else amount.snapped(Vector2.ONE * stepping)


## Where the pointer is on what is held: metres along the axis or the two, or degrees around it. Null: nowhere.
func _spot(camera: Camera3D, point: Vector2) -> Variant:
	var from := camera.project_ray_origin(point)
	var ray := camera.project_ray_normal(point)
	var axis: Vector3 = axes[held[1]].normalized()
	if held[0] == ARROW:
		# On the plane through the axis that is seen best.
		var normal := axis.cross(ray).cross(axis)
		if normal.length() < 0.01:
			return null
		var on_axis: Variant = Plane(normal.normalized(), start.origin).intersects_ray(from, ray)
		return Vector2(axis.dot(on_axis - start.origin), 0.0) if on_axis != null else null
	var one: Vector3 = axes[(held[1] + 1) % 3]
	var other: Vector3 = axes[(held[1] + 2) % 3]
	if held[0] == RING and absf(axis.dot(ray)) < 0.25:
		# Seen from the edge: pulled along like the rim of a wheel.
		var middle := camera.unproject_position(start.origin)
		var rim := camera.unproject_position(start.origin + axis.cross(-ray).normalized() * _pixel(camera, start.origin) * ROUND) - middle
		return Vector2(rad_to_deg((point - middle).dot(rim.normalized()) / maxf(rim.length(), 1.0)), 0.0)
	var spot: Variant = Plane(axis, start.origin).intersects_ray(from, ray)
	if spot == null:
		return null
	var flat := Vector2(one.dot(spot - start.origin), other.dot(spot - start.origin))
	return flat if held[0] == SQUARE else Vector2(rad_to_deg(flat.angle()), 0.0)
