@tool
extends Control
## One row of time with a block for each pose. A pose: all keys of its bones at one moment. A lower block holds only some of them.
## Pull a block and that pose moves. Pull what is between two and that time is stretched, all later poses move along.
## Pull the end and everything is stretched. A click goes there, and the line of the time can be pulled along, as well as from any place above or
## below the blocks. Shift and pull selects all poses on the way, Shift and a click one more; those selected move together.
## Ctrl and the wheel zooms, the wheel or the middle button scrolls.

signal retimed(from: PackedFloat64Array, to: PackedFloat64Array, length: float)
signal jumped(time: float)
signal marked(marker: StringName, time: float) # one of the moments of the blow was pulled
signal asked(time: float, marker: StringName) # the right button: put one there, or do something with that one
signal chose # other poses are selected now
signal looked # it was zoomed or scrolled
signal wanted(what: StringName) # copy, paste, delete by the keyboard
signal seen(pose: int) # which one the pointer is on, -1: none

enum { NONE, POSE, GAP, END, MARK, TIME, FRAME, LOOK }

const HURTS := Color(1.0, 0.25, 0.2)
const DRAWN := Color(0.45, 0.8, 1.0)
const LEAVES := { &"roll": Color(0.45, 1.0, 0.55), &"next": Color(1.0, 0.8, 0.3), &"walk": Color(0.85, 0.65, 1.0) } # how he gets out of a blow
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
var fixed := PackedVector2Array() # from when to when it hurts, if that is not said by markers in here
var over_mark := &""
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
var marks_before := {}
var span := 1.0
var zoom := 1.0
var start := 0.0 # the moment at the left edge
var chosen := PackedFloat64Array() # the poses that are selected
var frame_to := 0.0


func _init(group := false) -> void:
	small = group
	clip_contents = true
	focus_mode = FOCUS_CLICK
	custom_minimum_size.y = (22.0 if small else 62.0) * EditorInterface.get_editor_scale()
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
	var kept := PackedFloat64Array()
	for i in poses.size():
		if is_chosen(i):
			kept.append(poses[i])
	chosen = kept
	queue_redraw()


func is_chosen(pose: int) -> bool:
	return _is_in(chosen, poses[pose])


static func _is_in(times: PackedFloat64Array, time: float) -> bool:
	for one in times:
		if absf(one - time) < SAME:
			return true
	return false


func choose(times: PackedFloat64Array) -> void:
	chosen = times
	queue_redraw()
	chose.emit()


func look(from: float, how_near: float) -> void:
	zoom = clampf(how_near, 1.0, 40.0)
	start = clampf(from, 0.0, span - span / zoom)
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
	if pulled == MARK:
		marked.emit(over_mark, markers[over_mark])
	elif poses != before or not is_equal_approx(length, length_before):
		var went := PackedFloat64Array()
		for i in before.size():
			if _is_in(chosen, before[i]):
				went.append(poses[i])
		choose(went)
		retimed.emit(before, poses.duplicate(), length)


# ---------- the pointer ----------

func _gui_input(event: InputEvent) -> void:
	if event is InputEventMouseButton and event.pressed:
		grab_focus() # a click alone does not do it, and Delete would mean the node in the scene
	if _looks(event) or _selects(event):
		accept_event()
		return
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
			pulled = NONE if _is_fixed() else TIME if over == NONE else over
			far = false
			from_x = event.position.x
			before = poses.duplicate()
			length_before = length
			marks_before = markers.duplicate()
			if pulled in [NONE, TIME]:
				_click()
				jumped.emit(poses[over_at] if over == POSE else _at(event.position.x))
		elif pulled != NONE:
			if pulled == TIME:
				pass
			elif far:
				_done()
			else:
				_click()
				jumped.emit(poses[over_at] if pulled == POSE else clampf(_time(event.position.x), 0.0, length))
			pulled = NONE
			queue_redraw()
		accept_event()
	elif event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_RIGHT and event.pressed and pulled != NONE:
		poses = before.duplicate() # taken back while it is still held
		markers = marks_before.duplicate()
		length = length_before
		pulled = NONE
		queue_redraw()
		accept_event()
	elif event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_RIGHT and event.pressed:
		_find(event.position)
		if over == POSE and not is_chosen(over_at):
			choose(PackedFloat64Array([poses[over_at]]))
		asked.emit(poses[over_at] if over == POSE else between(&"roll", clampf(_near(_time(event.position.x)), 0.0, length)), over_mark if over == MARK else &"")
		accept_event()


## Zooming and scrolling.
func _looks(event: InputEvent) -> bool:
	if event is InputEventMouseMotion and pulled == LOOK:
		look(start - event.relative.x / _scale(), zoom)
		looked.emit()
		return true
	if not event is InputEventMouseButton:
		return false
	if event.button_index == MOUSE_BUTTON_MIDDLE and pulled in [NONE, LOOK]:
		pulled = LOOK if event.pressed else NONE
		return true
	var up: bool = event.button_index in [MOUSE_BUTTON_WHEEL_UP, MOUSE_BUTTON_WHEEL_LEFT]
	if not up and not event.button_index in [MOUSE_BUTTON_WHEEL_DOWN, MOUSE_BUTTON_WHEEL_RIGHT] or pulled != NONE:
		return false
	if event.ctrl_pressed:
		if event.pressed:
			var under := _time(event.position.x)
			var nearer := clampf(zoom * (1.25 if up else 0.8), 1.0, 40.0)
			look(under - (under - start) * zoom / nearer, nearer)
			looked.emit()
		return true
	if small and not event.shift_pressed and event.button_index in [MOUSE_BUTTON_WHEEL_UP, MOUSE_BUTTON_WHEEL_DOWN]:
		return false # the parts of the body scroll up and down
	if event.pressed:
		look(start + span / zoom * (-0.1 if up else 0.1), zoom)
		looked.emit()
	return true


## The poses that are selected, and what the keyboard does with them.
func _selects(event: InputEvent) -> bool:
	if event is InputEventMouseMotion and pulled == FRAME:
		far = far or absf(event.position.x - from_x) > 3.0
		frame_to = event.position.x
		queue_redraw()
		return true
	if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if event.pressed and event.shift_pressed:
			_find(event.position)
			pulled = FRAME
			far = false
			from_x = event.position.x
			frame_to = from_x
			return true
		if not event.pressed and pulled == FRAME:
			pulled = NONE
			var times := chosen.duplicate()
			for i in poses.size():
				var x := _x(poses[i])
				if far and x > minf(from_x, frame_to) and x < maxf(from_x, frame_to) and not is_chosen(i):
					times.append(poses[i])
				elif not far and over == POSE and over_at == i:
					if is_chosen(i):
						times = PackedFloat64Array(Array(times).filter(func(time: float) -> bool: return absf(time - poses[i]) >= SAME))
					else:
						times.append(poses[i])
			choose(times)
			return true
	if event is InputEventKey and event.pressed and pulled == NONE:
		if event.is_command_or_control_pressed() and event.keycode == KEY_A:
			choose(poses.duplicate())
			return true
		var what: StringName = &""
		if event.is_command_or_control_pressed():
			what = { KEY_C: &"copy", KEY_V: &"paste" }.get(event.keycode, &"")
		elif event.keycode in [KEY_DELETE, KEY_BACKSPACE]:
			what = &"delete"
		if what:
			if not event.echo:
				wanted.emit(what)
			return true
		if event.keycode == KEY_ESCAPE and chosen:
			choose(PackedFloat64Array())
			return true
	return false


## The beginning stays the beginning.
func _is_fixed() -> bool:
	return over == POSE and poses[over_at] < SAME


## A click selects the pose that is there and no other. On the time alone it leaves them as they are, so they can be copied to there.
func _click() -> void:
	if over == POSE:
		choose(PackedFloat64Array([poses[over_at]]))
	elif over == GAP:
		choose(PackedFloat64Array())


## The moment under the pointer, or that of a pose close by.
func _at(x: float) -> float:
	for pose in poses:
		if absf(x - _x(pose)) < 4.0 * EditorInterface.get_editor_scale():
			return pose
	return clampf(_time(x), 0.0, length)


func _pull(x: float) -> void:
	if pulled == TIME:
		jumped.emit(_at(x))
		return
	var by := (x - from_x) / _scale()
	poses = before.duplicate()
	length = length_before
	var last := before.size() - 1
	var at_end := length_before - before[-1] < 0.005 # the movement ends with its last pose
	match pulled:
		MARK:
			markers[over_mark] = between(over_mark, _near(marks_before[over_mark] + by))
		POSE when chosen.size() > 1 and _is_in(chosen, before[over_at]):
			by = _near(before[over_at] + by) - before[over_at]
			var goes := range(before.size()).filter(func(i: int) -> bool: return before[i] >= SAME and _is_in(chosen, before[i]))
			for i: int in goes:
				if not i - 1 in goes:
					by = maxf(by, minf(0.0, before[i - 1] + LEAST - before[i]))
			for i: int in goes:
				if i < last and not i + 1 in goes:
					by = minf(by, maxf(0.0, before[i + 1] - LEAST - before[i]))
			for i: int in goes:
				poses[i] = before[i] + by
			if last in goes:
				length = poses[last] if at_end and not small else maxf(length_before, poses[last])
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
	if pulled != MARK:
		for marker: StringName in marks_before:
			markers[marker] = minf(moved(marks_before[marker], before, poses, length_before, length), length)


## Where a moment goes when the poses around it are moved.
static func moved(time: float, from: PackedFloat64Array, to: PackedFloat64Array, was: float, now: float) -> float:
	for i in from.size():
		if absf(time - from[i]) < SAME:
			return to[i] + time - from[i]
		if time < from[i]:
			return to[i] - (from[i] - time) if i == 0 else remap(time, from[i - 1], from[i], to[i - 1], to[i])
	return to[-1] + time - from[-1] if was - from[-1] < SAME else remap(time, from[-1], was, to[-1], now)


## Drawn back, then it begins to hurt, then it ceases to: none passes another.
func between(marker: StringName, time: float) -> float:
	var of := str(marker)
	var number := of.get_slice(" ", 1) if " " in of else ""
	var least := 0.0
	var most := length
	if of.begins_with("hit_to"):
		least = markers.get(StringName(of.replace("hit_to", "hit_from")), 0.0) + LEAST
		if number == "":
			most = markers.get(&"hit_from 2", length)
	elif of.begins_with("hit_from"):
		most = markers.get(StringName(of.replace("hit_from", "hit_to")), length) - LEAST
		if number == "":
			least = markers.get(&"raised", 0.0) + LEAST
		else:
			least = markers.get(&"hit_to" if number == "2" else StringName("hit_to %d" % (int(number) - 1)), 0.0)
	elif of == "raised":
		most = markers.get(&"hit_from", length) - LEAST
	elif LEAVES.has(marker) or of == "free": # not before the last cut is over
		for other: StringName in markers:
			if str(other).begins_with("hit_to"):
				least = maxf(least, markers[other] + LEAST)
		if of != "free":
			most = markers.get(&"free", length)
	return clampf(time, least, maxf(least, most))


## From when to when it hurts.
func hurting() -> PackedVector2Array:
	var all := fixed.duplicate()
	for marker: StringName in markers:
		var end := StringName(str(marker).replace("hit_from", "hit_to"))
		if str(marker).begins_with("hit_from") and markers.has(end):
			all.append(Vector2(markers[marker], markers[end]))
	return all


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
	over_mark = &""
	if not small and at.y < _top():
		near = 8.0 * EditorInterface.get_editor_scale()
		for marker: StringName in markers:
			if absf(at.x - _x(markers[marker])) < near:
				near = absf(at.x - _x(markers[marker]))
				what = MARK
				which = markers.keys().find(marker)
				over_mark = marker
	if what in [NONE, END] and absf(at.x - _x(now)) < 4.0 * EditorInterface.get_editor_scale():
		what = TIME
	elif what in [NONE, POSE] and not small and (at.y < _top() or at.y > _top() + 26.0 * EditorInterface.get_editor_scale()):
		what = NONE # the strips above and below the blocks belong to the time
		which = -1
	elif what == NONE:
		for i in range(1, poses.size()):
			if at.x > _x(poses[i - 1]) and at.x < _x(poses[i]):
				what = GAP
				which = i
	var first := what == POSE and poses[which] < SAME
	if first:
		mouse_default_cursor_shape = CURSOR_POINTING_HAND
	else:
		mouse_default_cursor_shape = CURSOR_POINTING_HAND if what == NONE else CURSOR_MOVE if what == POSE else CURSOR_HSIZE
	if what != over or which != over_at:
		over = what
		over_at = which
		tooltip_text = {
			TIME: "Pull: the body follows",
			NONE: "Click or pull: go there. Shift and pull: select poses. Ctrl and wheel: zoom. Right button: more",
			POSE: "The first pose stays where it is. Click: go there" if first else "Pull: this pose comes earlier or later, all bones of this row together. Click: go there. Shift and click: select it as well. Right button: copy, paste, delete",
			GAP: "Pull: more or less time between these two poses, all later ones move along. Right button: a new pose here",
			END: "Pull: stretch everything",
			MARK: "%s, %s s. Pull to move it" % [_means(over_mark), _said(markers.get(over_mark, 0.0))],
		}[what]
		seen.emit(which if what == POSE else -1)
		queue_redraw()


# ---------- what is seen ----------

func _means(marker: StringName) -> String:
	if str(marker).begins_with("hit_from"):
		return "From here on the blow hurts"
	if str(marker).begins_with("hit_to"):
		return "Until here the blow hurts"
	return { &"raised": "Drawn back as far as it goes", &"free": "From here on the blow is over", &"roll": "From here on he can roll out of it", &"next": "From here on the next blow can begin, or anything else that has a button", &"walk": "From here on he can walk away", &"jump": "The feet leave the ground" }.get(marker, str(marker))


## Under the strip with the moments of the blow.
func _top() -> float:
	return (2.0 if small else 20.0) * EditorInterface.get_editor_scale()


func _scale() -> float:
	return (size.x - 24.0 * EditorInterface.get_editor_scale()) * zoom / span


func _x(time: float) -> float:
	return 12.0 * EditorInterface.get_editor_scale() + (time - start) * _scale()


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
	var top := _top()
	var high := (18.0 if small else 26.0) * unit
	draw_rect(Rect2(Vector2.ZERO, size), Color(0, 0, 0, 0.25))
	draw_rect(Rect2(_x(0.0), top, length * _scale(), high), Color(1, 1, 1, 0.07))
	for hurt in hurting():
		draw_rect(Rect2(_x(hurt.x), top, (hurt.y - hurt.x) * _scale(), high), Color(HURTS, 0.3))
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
		var block := Rect2(_x(poses[i]) - wide * 0.5, top + high - tall, wide, tall)
		draw_rect(block, colour)
		if _is_in(chosen, before[i] if pulled == POSE and before.size() == poses.size() else poses[i]):
			draw_rect(block.grow(1.5 * unit), accent, false, 2.0 * unit)
	if pulled == FRAME:
		draw_rect(Rect2(minf(from_x, frame_to), 0.0, absf(frame_to - from_x), size.y), Color(accent, 0.25))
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
	for hurt in hurting():
		var strip := Rect2(_x(hurt.x), unit, (hurt.y - hurt.x) * _scale(), top - 3.0 * unit)
		draw_rect(strip, Color(HURTS, 0.85))
		var says := "hits %s to %s" % [_said(hurt.x), _said(hurt.y)]
		if font.get_string_size(says, HORIZONTAL_ALIGNMENT_LEFT, -1, letters).x > strip.size.x - 6.0 * unit:
			says = "hits"
		if font.get_string_size(says, HORIZONTAL_ALIGNMENT_LEFT, -1, letters).x < strip.size.x - 6.0 * unit:
			draw_string(font, Vector2(strip.position.x + 5.0 * unit, letters + unit), says, HORIZONTAL_ALIGNMENT_LEFT, -1, letters, Color.WHITE)
	for marker: StringName in markers:
		var x := _x(markers[marker])
		var hurts := str(marker).begins_with("hit_")
		var colour: Color = HURTS if hurts else LEAVES.get(marker, DRAWN)
		draw_line(Vector2(x, 0), Vector2(x, top - 2.0 * unit), Color.WHITE if over == MARK and over_mark == marker else colour, (3.0 if hurts else 2.0) * unit)
		if not hurts:
			var wide := font.get_string_size(marker, HORIZONTAL_ALIGNMENT_LEFT, -1, letters).x
			draw_string(font, Vector2(x - wide - 4.0 * unit if x - wide > 4.0 * unit else x + 4.0 * unit, letters + unit), marker, HORIZONTAL_ALIGNMENT_LEFT, -1, letters, colour)
	var end := _x(length)
	draw_rect(Rect2(end + 3.0 * unit, top - 4.0 * unit, 6.0 * unit, high + 8.0 * unit), Color.WHITE if over == END else Color(1, 1, 1, 0.55))
	draw_string(font, Vector2(end + 14.0 * unit, top + high * 0.5 + letters * 0.35), _said(length) + " s", HORIZONTAL_ALIGNMENT_LEFT, -1, letters)
	draw_line(Vector2(_x(now), 0), Vector2(_x(now), size.y), accent, 2.0 * unit)
