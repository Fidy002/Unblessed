@tool
extends Control
## One row of time with a block for each pose. A pose: all keys of its bones at one moment. A lower block holds only some of them.
## Pull a block and that pose moves. Pull what is between two and that time is stretched, all later poses move along.
## Pull the end and everything is stretched. A click goes there.

signal retimed(from: PackedFloat64Array, to: PackedFloat64Array, length: float)
signal jumped(time: float)
signal seen(pose: int) # which one the pointer is on, -1: none

enum { NONE, POSE, GAP, END }

const SAME := 0.003 # seconds: keys this close to each other are one pose
const LEAST := 0.01 # seconds between two poses, so none passes another
const ROOM := 1.35 # how much more time than the movement has is there to pull things into

var tracks: Array = [] # the ones this row is about
var small := false # one of the groups: lower, without numbers, and the length of the movement is not its business
var hints := PackedFloat64Array() # moments of the poses of all, a pose of a group snaps to them
var poses := PackedFloat64Array()
var parts: Array[Array] = [] # for each pose the tracks that have a key in it
var moving := 0 # how many tracks have more than one key
var markers := {}
var length := 1.0
var loops := false
var now := 0.0

var over := NONE
var over_at := -1
var pulled := NONE
var from_x := 0.0
var far := false # it was really pulled, not just clicked
var before := PackedFloat64Array()
var length_before := 1.0
var span := 1.0


func _init(group := false) -> void:
	small = group
	custom_minimum_size.y = (22.0 if small else 58.0) * EditorInterface.get_editor_scale()
	mouse_exited.connect(func() -> void:
		if pulled == NONE:
			over = NONE
			seen.emit(-1)
			queue_redraw())


func read(movement: Animation) -> void:
	pulled = NONE
	length = movement.length
	loops = movement.loop_mode != Animation.LOOP_NONE
	var all := []
	moving = 0
	for track: int in tracks:
		if movement.track_get_key_count(track) > 1:
			moving += 1
		for key in movement.track_get_key_count(track):
			all.append([movement.track_get_key_time(track, key), track])
	all.sort_custom(func(a: Array, b: Array) -> bool: return a[0] < b[0])
	poses.clear()
	parts.clear()
	for key: Array in all:
		if poses.is_empty() or key[0] - poses[-1] > SAME:
			poses.append(key[0])
			parts.append([])
		if not key[1] in parts[-1]:
			parts[-1].append(key[1])
	markers.clear()
	if not small:
		for marker in movement.get_marker_names():
			markers[marker] = movement.get_marker_time(marker)
		span = maxf(maxf(length, poses[-1] if poses else 0.0), 0.05) * ROOM
	queue_redraw()


func show_now(time: float) -> void:
	if time != now:
		now = time
		queue_redraw()


func is_whole(pose: int) -> bool:
	return parts[pose].size() >= moving * 0.9 # one finger that has a key of its own somewhere does not make all others half


## All poses in the same proportion until the last one is at this moment, and there the movement ends.
func stretch(seconds: float) -> void:
	_change(func() -> void: _stretch(seconds, length_before if loops else before[-1]))


## All of it takes this long, and what comes after the last pose is stretched with it.
func scale_to(seconds: float) -> void:
	_change(func() -> void: _stretch(seconds, length_before))


func _change(how: Callable) -> void:
	if pulled != NONE or poses.size() < 2 or length <= 0.0 or poses[-1] <= 0.0:
		return
	before = poses.duplicate()
	length_before = length
	how.call()
	_done()


func _stretch(seconds: float, whole: float) -> void:
	var least := INF
	for i in range(1, before.size()):
		least = minf(least, before[i] - before[i - 1])
	seconds = maxf(seconds, whole * minf(1.0, LEAST / least))
	for i in before.size():
		poses[i] = before[i] * seconds / whole
	length = seconds


func _done() -> void:
	if poses != before or not is_equal_approx(length, length_before):
		retimed.emit(before, poses.duplicate(), length)


# ---------- the pointer ----------

func _gui_input(event: InputEvent) -> void:
	if event is InputEventMouseMotion:
		if pulled == NONE:
			_find(event.position)
		elif far or absf(event.position.x - from_x) > 3.0:
			far = true
			_pull(event.position.x)
			queue_redraw()
	elif event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if event.pressed:
			_find(event.position)
			pulled = NONE if _is_fixed() else over
			far = false
			from_x = event.position.x
			before = poses.duplicate()
			length_before = length
			if pulled == NONE:
				jumped.emit(poses[over_at] if over == POSE else clampf(_time(event.position.x), 0.0, length))
		elif pulled != NONE:
			if far:
				_done()
			else:
				jumped.emit(poses[over_at] if pulled == POSE else clampf(_time(event.position.x), 0.0, length))
			pulled = NONE
			queue_redraw()
		accept_event()
	elif event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_RIGHT and event.pressed and pulled != NONE:
		poses = before.duplicate() # taken back while it is still held
		length = length_before
		pulled = NONE
		queue_redraw()
		accept_event()


## The beginning stays the beginning.
func _is_fixed() -> bool:
	return over == POSE and poses[over_at] < SAME


func _pull(x: float) -> void:
	var by := (x - from_x) / _scale()
	poses = before.duplicate()
	length = length_before
	var last := before.size() - 1
	var at_end := length_before - before[-1] < 0.005 # the movement ends with its last pose
	match pulled:
		POSE:
			var i := over_at
			var to := maxf(_near(before[i] + by), minf(before[i], before[i - 1] + LEAST) if i > 0 else 0.0)
			if i < last:
				to = minf(to, maxf(before[i], before[i + 1] - LEAST))
			poses[i] = to
			if i == last:
				length = to if at_end and not small else maxf(length_before, to)
		GAP:
			var i := over_at # the pose at its right end
			by = maxf(_near(before[i] + by), minf(before[i], before[i - 1] + LEAST)) - before[i]
			for later in range(i, before.size()):
				poses[later] = before[later] + by
			length = length_before + by if (at_end or loops) and not small else maxf(length_before, poses[-1])
		END:
			_stretch(_round(length_before + by), length_before)


func _find(at: Vector2) -> void:
	var what := NONE
	var which := -1
	var near := 5.0 * EditorInterface.get_editor_scale()
	for i in poses.size():
		var off := absf(at.x - _x(poses[i])) - _wide(i) * 0.5
		if off < near:
			near = off
			what = POSE
			which = i
	if not small and poses.size() > 1 and at.x - _x(length) > (0.0 if what == POSE else -6.0 * EditorInterface.get_editor_scale()) and at.x - _x(length) < 16.0 * EditorInterface.get_editor_scale():
		what = END
	if what == NONE:
		for i in range(1, poses.size()):
			if at.x > _x(poses[i - 1]) and at.x < _x(poses[i]):
				what = GAP
				which = i
	var fixed := what == POSE and poses[which] < SAME
	if fixed:
		mouse_default_cursor_shape = CURSOR_POINTING_HAND
	else:
		mouse_default_cursor_shape = CURSOR_ARROW if what == NONE else CURSOR_MOVE if what == POSE else CURSOR_HSIZE
	if what != over or which != over_at:
		over = what
		over_at = which
		tooltip_text = {
			NONE: "Click: go there",
			POSE: "The first pose stays where it is. Click: go there" if fixed else "Pull: this pose comes earlier or later, all bones of this row together. Click: go there",
			GAP: "Pull: more or less time between these two poses, all later ones move along",
			END: "Pull: stretch everything",
		}[what]
		seen.emit(which if what == POSE else -1)
		queue_redraw()


# ---------- what is seen ----------

func _scale() -> float:
	return (size.x - 24.0 * EditorInterface.get_editor_scale()) / span


func _x(time: float) -> float:
	return 12.0 * EditorInterface.get_editor_scale() + time * _scale()


func _time(x: float) -> float:
	return (x - _x(0.0)) / _scale()


func _round(time: float) -> float:
	return snappedf(time, 0.005)


## Exactly, but no longer than it has to be.
func _said(time: float) -> String:
	return String.num(time, 3).pad_decimals(2) if is_equal_approx(snappedf(time, 0.01), snappedf(time, 0.001)) else String.num(time, 3)


## A pose of a group goes to a moment where others have one, if it is pulled close to it.
func _near(time: float) -> float:
	for hint in hints:
		if absf(hint - time) * _scale() < 6.0 * EditorInterface.get_editor_scale():
			return hint
	return _round(time)


func _wide(i: int) -> float:
	var free := INF
	if i > 0:
		free = poses[i] - poses[i - 1]
	if i < poses.size() - 1:
		free = minf(free, poses[i + 1] - poses[i])
	return clampf(free * _scale() * 0.7, 3.0, 18.0 * EditorInterface.get_editor_scale())


func _draw() -> void:
	var unit := EditorInterface.get_editor_scale()
	var font := get_theme_default_font()
	var letters := int(12 * unit)
	var accent := get_theme_color(&"accent_color", &"Editor")
	var top := (2.0 if small else 16.0) * unit
	var high := (18.0 if small else 26.0) * unit
	draw_rect(Rect2(Vector2.ZERO, size), Color(0, 0, 0, 0.25))
	draw_rect(Rect2(_x(0.0), top, length * _scale(), high), Color(1, 1, 1, 0.07))
	for i in range(1, poses.size()):
		var left := _x(poses[i - 1])
		var right := _x(poses[i])
		if over == GAP and over_at == i:
			draw_rect(Rect2(left, top, right - left, high), Color(accent, 0.3))
		var says := _said(poses[i] - poses[i - 1])
		var wide := font.get_string_size(says, HORIZONTAL_ALIGNMENT_LEFT, -1, letters).x
		if right - left - _wide(i) * 0.5 - _wide(i - 1) * 0.5 > wide + 4.0:
			draw_string(font, Vector2((left + right - wide) * 0.5, top + high * 0.5 + letters * 0.35), says, HORIZONTAL_ALIGNMENT_LEFT, -1, letters, Color(1, 1, 1, 0.5))
	for i in poses.size():
		var wide := _wide(i)
		var there := absf(now - poses[i]) < SAME
		var colour := Color.WHITE if there else Color(0.95, 0.65, 0.2)
		if over == POSE and over_at == i:
			colour = colour.lightened(0.4)
		var tall := high if is_whole(i) else high * 0.5
		draw_rect(Rect2(_x(poses[i]) - wide * 0.5, top + high - tall, wide, tall), colour)
	if small:
		draw_line(Vector2(_x(now), 0), Vector2(_x(now), size.y), accent, 2.0 * unit)
		return
	var free_from := -INF
	for i in poses.size():
		var says := _said(poses[i])
		var wide := font.get_string_size(says, HORIZONTAL_ALIGNMENT_LEFT, -1, letters).x
		var at := _x(poses[i]) - wide * 0.5
		if at > free_from or i == over_at and over == POSE:
			draw_string(font, Vector2(at, top + high + letters + 1.0), says, HORIZONTAL_ALIGNMENT_LEFT, -1, letters, Color(1, 1, 1, 0.8))
			free_from = at + wide + 5.0
	for marker: StringName in markers:
		if pulled == NONE:
			var x := _x(markers[marker])
			draw_line(Vector2(x, 0), Vector2(x, top + high), Color(0.4, 1.0, 0.5, 0.8), unit)
			draw_string(font, Vector2(x + 3.0, letters - 1.0), marker, HORIZONTAL_ALIGNMENT_LEFT, -1, letters, Color(0.4, 1.0, 0.5))
	var end := _x(length)
	draw_rect(Rect2(end + 3.0 * unit, top - 4.0 * unit, 6.0 * unit, high + 8.0 * unit), Color.WHITE if over == END else Color(1, 1, 1, 0.55))
	draw_string(font, Vector2(end + 14.0 * unit, top + high * 0.5 + letters * 0.35), _said(length) + " s", HORIZONTAL_ALIGNMENT_LEFT, -1, letters)
	draw_line(Vector2(_x(now), 0), Vector2(_x(now), size.y), accent, 2.0 * unit)
