@tool
extends VBoxContainer
## The movement that is open in the animation panel as one row, a block for each pose. It lies in that panel in place of the tracks, and the
## buttons Poses and Tracks beside the list of movements change between the two. Should a later Godot build its panel another way, so that the
## place is not found, it lies between the 3D view and the panel.
## Under it the same for parts of the body: left, right and middle, and in those hand, fingers, arm, leg and so on.
## It only moves keys that are there. It makes none, and names and order of the tracks stay as they are.

const Row := preload("pose_row.gd")

# Which bones are what. The first that fits counts.
const KINDS := [
	["^(thumb)", "Thumb"], ["^index", "Index"], ["^middle", "Middle finger"], ["^ring", "Ring finger"], ["^pinky", "Pinky"],
	["^extra_0?(\\d+)", "Extra arm "], ["^low_hand", "Lower hand"], ["^low_", "Lower arm"], ["^front", "Front leg"], ["^hind", "Hind leg"],
	["hand|^arm._end", "Hand"], ["clavicle|arm", "Arm"], ["foot|^ball|^bein._end", "Foot"], ["thigh|calf|leg|^bein", "Leg"],
	["pelvis|hips|^root", "Hips"], ["spine|chest", "Back"], ["neck", "Neck"], ["head", "Head"], ["jaw", "Jaw"], ["tail", "Tail"], ["wing", "Wing"],
]
const SIDES := ["Left", "Right", "Middle"]
const NAMES_WIDE := 190.0
const RIGHT_WIDE := 165.0
const HIGHEST := 230.0 # of all groups together under the 3D view, from there on they scroll. In the panel they get all there is
const LOWEST := 100.0 # of them in the panel, so that it never hides them
const KEPT := ["animation_desk", "poses"] # where the editor remembers which of the two was seen last

var undo: EditorUndoRedoManager
var view: Node3D # the doll with its weapon, see DollView.cs. It knows when a blow hurts that has no markers
var row: Row
var open: Button
var title: Label
var says: Label # which bones are in a pose
var takes: SpinBox
var fill: Button
var held := [] # what was copied: seconds after the first of them, path, type, value, transition
var chosen_in: Array = [] # the tracks of the row in which poses are selected
var doubled: Button # only there when there is something to put right
var folds: ScrollContainer
var lines: VBoxContainer
var rows: Array[Row] = [] # of the groups that are open
var unfolded := {} # name of a group: true

var switch: HBoxContainer # the two buttons. Null: it is not in the panel
var theirs: Array[Control] = [] # what the panel shows of the tracks
var wanted := true # poses, not tracks

var movement: Animation
var kinds := {} # track: [side, kind]
var cursor: SpinBox # of the animation panel: where its timeline is
var waiting := false # it has changed and is read again in a moment
var chosen_times := PackedFloat64Array()
var telling := false # the field is being filled in, nobody typed


func _init(with: EditorUndoRedoManager = null) -> void:
	undo = with
	var unit := EditorInterface.get_editor_scale()
	var line := HBoxContainer.new()
	add_child(line)
	var left := HBoxContainer.new()
	left.custom_minimum_size.x = NAMES_WIDE * unit
	line.add_child(left)
	open = Button.new()
	open.flat = true
	open.text = "▸"
	open.focus_mode = FOCUS_NONE
	open.tooltip_text = "Show the parts of the body, each with a row of its own"
	open.pressed.connect(_fold.bind("all"))
	left.add_child(open)
	var names := VBoxContainer.new()
	names.alignment = ALIGNMENT_CENTER
	names.size_flags_horizontal = SIZE_EXPAND_FILL
	left.add_child(names)
	title = Label.new()
	says = Label.new()
	says.add_theme_font_size_override(&"font_size", int(11 * unit))
	says.modulate.a = 0.7
	for label: Label in [title, says]:
		label.clip_text = true
		label.mouse_filter = MOUSE_FILTER_PASS
		names.add_child(label)
	row = _row(false)
	line.add_child(row)
	var right := HBoxContainer.new()
	right.custom_minimum_size.x = RIGHT_WIDE * unit
	right.alignment = ALIGNMENT_END
	line.add_child(right)
	fill = Button.new()
	fill.text = "Fill"
	fill.focus_mode = FOCUS_NONE
	fill.size_flags_vertical = SIZE_SHRINK_CENTER
	fill.tooltip_text = "The movement is longer than its poses: stretch them all until the last one is at the end"
	fill.pressed.connect(func() -> void: row.stretch(row.length))
	right.add_child(fill)
	doubled = Button.new()
	doubled.text = "Mend"
	doubled.focus_mode = FOCUS_NONE
	doubled.size_flags_vertical = SIZE_SHRINK_CENTER
	doubled.tooltip_text = "Some bones have two keys at almost the same moment, and between those they spin. This makes one of them, with what was keyed last"
	doubled.pressed.connect(_mend)
	right.add_child(doubled)
	takes = SpinBox.new()
	takes.min_value = 0.05
	takes.max_value = 600.0
	takes.step = 0.001
	takes.custom_arrow_step = 0.01
	takes.suffix = "s"
	takes.size_flags_vertical = SIZE_SHRINK_CENTER
	takes.tooltip_text = "How long all of it takes. Another number stretches every pose evenly"
	takes.value_changed.connect(_typed)
	right.add_child(takes)
	folds = ScrollContainer.new()
	folds.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	folds.vertical_scroll_mode = ScrollContainer.SCROLL_MODE_RESERVE
	add_child(folds)
	lines = VBoxContainer.new()
	lines.size_flags_horizontal = SIZE_EXPAND_FILL
	lines.add_theme_constant_override(&"separation", 1)
	folds.add_child(lines)
	folds.hide()
	hide()


func _exit_tree() -> void:
	_watch(null)


# ---------- its place ----------

## Into the animation panel. False: it is not built as it was, and nothing has been touched.
func move_in() -> bool:
	var panels := EditorInterface.get_base_control().find_children("*", "AnimationPlayerEditor", true, false)
	var all := panels[0].find_children("*", "AnimationTrackEditor", true, false) if panels else []
	var list: OptionButton = null # of the movements
	if all:
		for box in panels[0].find_children("*", "HBoxContainer", true, false):
			if list == null and not all[0].is_ancestor_of(box):
				for child in box.get_children():
					if child is OptionButton:
						list = child
	var parts: Array[Control] = []
	if all:
		for child in all[0].get_children():
			if child is MarginContainer or child is HFlowContainer:
				parts.append(child)
	if list == null or not parts.any(func(one: Control) -> bool: return one is MarginContainer):
		return false
	theirs = parts
	wanted = EditorInterface.get_editor_settings().get_project_metadata(KEPT[0], KEPT[1], true)
	switch = HBoxContainer.new()
	switch.add_theme_constant_override(&"separation", 0)
	var either := ButtonGroup.new()
	for poses: bool in [true, false]:
		var button := Button.new()
		button.toggle_mode = true
		button.button_group = either
		button.auto_translate_mode = AUTO_TRANSLATE_MODE_DISABLED
		button.focus_mode = FOCUS_NONE
		button.text = "Poses" if poses else "Tracks"
		button.tooltip_text = "Show the movement as poses, for the whole body and for its parts" if poses else "Show every track with its keys"
		button.button_pressed = poses == wanted
		button.pressed.connect(_choose.bind(poses))
		switch.add_child(button)
	list.get_parent().add_child(switch)
	list.get_parent().move_child(switch, list.get_index() + 1)
	if get_parent():
		get_parent().remove_child(self)
		folds.custom_minimum_size.y = 0.0
	all[0].add_child(self)
	all[0].move_child(self, 0)
	size_flags_vertical = SIZE_EXPAND_FILL
	folds.size_flags_vertical = SIZE_EXPAND_FILL
	unfolded["all"] = true
	_show()
	return true


## Everything in the panel is as it was before.
func move_out() -> void:
	for one in theirs:
		if is_instance_valid(one):
			one.show()
	theirs = []
	if switch:
		switch.queue_free()
	if get_parent():
		get_parent().remove_child(self)


func _choose(poses: bool) -> void:
	wanted = poses
	EditorInterface.get_editor_settings().set_project_metadata(KEPT[0], KEPT[1], wanted)
	_show()


func _show() -> void:
	visible = movement != null and (switch == null or wanted)
	if switch:
		switch.visible = movement != null
	for one in theirs:
		if is_instance_valid(one):
			one.visible = not visible


func _process(_delta: float) -> void:
	var player := _player()
	var now: Animation = null
	if player and player.assigned_animation != &"RESET" and player.has_animation(player.assigned_animation):
		now = player.get_animation(player.assigned_animation)
	if now != movement:
		_watch(now)
		title.text = str(player.assigned_animation) if now else ""
		title.tooltip_text = title.text
	if movement and is_visible_in_tree():
		if not is_instance_valid(cursor):
			cursor = _cursor()
		var at := cursor.value if cursor else 0.0
		if absf(player.current_animation_position - at) < movement.step: # exact, where that is rounded
			at = player.current_animation_position
		var hurts: PackedVector2Array = view.Fixed() if is_instance_valid(view) else PackedVector2Array()
		for one: Row in [row] + rows:
			one.show_now(at)
			var there := hurts if one == row else row.hurting()
			if one.fixed != there:
				one.fixed = there
				one.queue_redraw()


func _row(small: bool) -> Row:
	var made := Row.new(small)
	made.size_flags_horizontal = SIZE_EXPAND_FILL
	made.retimed.connect(_retime.bind(made))
	made.jumped.connect(_jump)
	made.marked.connect(_mark)
	made.asked.connect(_ask.bind(made))
	made.chose.connect(_chose.bind(made))
	made.looked.connect(_looked.bind(made))
	made.wanted.connect(func(what: StringName) -> void: _wanted(what, made, _now()))
	made.seen.connect(_say.bind(made))
	return made


## The one of the open scene, or the one that is selected.
func _player() -> AnimationPlayer:
	var root := EditorInterface.get_edited_scene_root()
	if root == null:
		return null
	for node in EditorInterface.get_selection().get_selected_nodes():
		if node is AnimationPlayer:
			return node
	var named := root.get_node_or_null("Animations") as AnimationPlayer
	if named:
		return named
	var all := root.find_children("*", "AnimationPlayer", true, false)
	return all[0] if all else null


func _watch(what: Animation) -> void:
	if movement and movement.changed.is_connected(_later):
		movement.changed.disconnect(_later)
	movement = what
	row.chosen.clear()
	chosen_in = []
	row.look(0.0, 1.0)
	for one in rows:
		one.chosen.clear()
	_show()
	if movement:
		movement.changed.connect(_later)
		_read()


## While it is being changed it is not whole for moments, and says so many times.
func _later() -> void:
	if not waiting:
		waiting = true
		_read.call_deferred()


func _read() -> void:
	waiting = false
	if movement == null:
		return
	_sort()
	row.tracks = range(movement.get_track_count())
	row.read(movement)
	fill.visible = not row.loops and row.poses.size() > 1 and row.length - row.poses[-1] > 0.005
	doubled.visible = _single(movement) != null
	telling = true
	takes.value = row.length
	telling = false
	_lay()
	_say(-1, row)


func _typed(seconds: float) -> void:
	if telling:
		return
	takes.get_line_edit().release_focus() # so that Ctrl+Z means the movement again
	row.scale_to(seconds)
	_read.call_deferred()


## As if its number had been typed into the animation panel: the timeline and the body follow.
func _jump(time: float) -> void:
	if cursor:
		cursor.value = time
	# The field of the editor rounds to its steps, but a click on a pose means that pose.
	var player := _player()
	if player and movement:
		player.seek(time, true)


func _cursor() -> SpinBox:
	for panel in EditorInterface.get_base_control().find_children("*", "AnimationPlayerEditor", true, false):
		var fields := panel.find_children("*", "SpinBox", true, false)
		if fields:
			return fields[0]
	return null


# ---------- parts of the body ----------

## To which side and to what each track belongs, by the name of its bone and, where that says no side, by where the bone is.
func _sort() -> void:
	kinds.clear()
	var root := EditorInterface.get_edited_scene_root()
	var left := RegEx.create_from_string("(^|_)l(_|$)|^(arm|bein)L")
	var right := RegEx.create_from_string("(^|_)r(_|$)|^(arm|bein)R")
	for track in movement.get_track_count():
		var path := movement.track_get_path(track)
		var bone := str(path.get_concatenated_subnames())
		var side := "Middle"
		if left.search(bone):
			side = "Left"
		elif right.search(bone):
			side = "Right"
		else:
			var body := root.get_node_or_null(NodePath(path.get_concatenated_names())) as Skeleton3D if root else null
			var at := body.find_bone(bone) if body else -1
			if at >= 0:
				var x := body.get_bone_global_rest(at).origin.x
				side = "Middle" if absf(x) < 0.02 else "Left" if x > 0.0 else "Right"
		var kind := "Other"
		for one: Array in KINDS:
			var found := RegEx.create_from_string(one[0]).search(bone.to_lower())
			if found:
				kind = one[1] + (found.get_string(1) if one[1].ends_with(" ") else "")
				break
		kinds[track] = [side, kind]


func _fold(what: String) -> void:
	if unfolded.has(what):
		unfolded.erase(what)
	else:
		unfolded[what] = true
	_lay()


## One line for each group that is to be seen.
func _lay() -> void:
	var here := folds.scroll_vertical
	var writes: Array = [] # the tracks of the row that has the keyboard: the new one gets it back
	for one in rows:
		if one.has_focus():
			writes = one.tracks
	rows.clear()
	for line in lines.get_children():
		lines.remove_child(line)
		line.queue_free()
	open.text = "▾" if unfolded.has("all") else "▸"
	folds.visible = unfolded.has("all")
	if not folds.visible:
		if writes:
			row.grab_focus()
		return
	for side: String in SIDES:
		var all := kinds.keys().filter(func(track: int) -> bool: return kinds[track][0] == side)
		if all.is_empty():
			continue
		_line(side, side, all, 0)
		if not unfolded.has(side):
			continue
		var order := KINDS.map(func(one: Array) -> String: return one[1])
		var there := []
		for track: int in all:
			if not kinds[track][1] in there:
				there.append(kinds[track][1])
		there.sort_custom(func(a: String, b: String) -> bool: return [_place(order, a), a] < [_place(order, b), b])
		for kind: String in there:
			_line(side + kind, kind, all.filter(func(track: int) -> bool: return kinds[track][1] == kind), 1)
	var unit := EditorInterface.get_editor_scale()
	folds.custom_minimum_size.y = minf(lines.get_combined_minimum_size().y, (HIGHEST if switch == null else LOWEST) * unit)
	folds.set_deferred(&"scroll_vertical", here)
	if writes:
		for one: Row in [row] + rows:
			if one.tracks == writes:
				one.grab_focus()
				return
		row.grab_focus()


## From the shoulder down: arm, hand, fingers, then the leg.
func _place(order: Array, kind: String) -> int:
	var first := ["Arm", "Hand"].find(kind)
	if first >= 0:
		return first - 2
	for i in order.size():
		if kind.begins_with(order[i]):
			return i
	return order.size()


func _line(key: String, text: String, tracks: Array, deep: int) -> void:
	var unit := EditorInterface.get_editor_scale()
	var line := HBoxContainer.new()
	var name := Button.new()
	name.flat = true
	name.focus_mode = FOCUS_NONE
	name.alignment = HORIZONTAL_ALIGNMENT_LEFT
	name.clip_text = true
	name.custom_minimum_size = Vector2(NAMES_WIDE * unit, 0)
	name.add_theme_font_size_override(&"font_size", int(12 * unit))
	name.text = "      ".repeat(deep + 1) + (("▾ " if unfolded.has(key) else "▸ ") if deep == 0 else "") + text
	name.tooltip_text = ", ".join(tracks.map(_bone))
	if deep == 0:
		name.pressed.connect(_fold.bind(key))
	line.add_child(name)
	var one := _row(true)
	one.tracks = tracks
	one.hints = row.poses
	if one.tracks == chosen_in:
		one.chosen = chosen_times
	one.read(movement)
	one.span = row.span
	one.look(row.start, row.zoom)
	line.add_child(one)
	var free := Control.new()
	free.custom_minimum_size.x = RIGHT_WIDE * unit - folds.get_v_scroll_bar().get_combined_minimum_size().x
	line.add_child(free)
	lines.add_child(line)
	rows.append(one)


func _bone(track: int) -> String:
	var bone := str(movement.track_get_path(track).get_concatenated_subnames())
	return bone if bone else str(movement.track_get_path(track))


## What is in the pose under the pointer.
func _say(pose: int, of: Row) -> void:
	if pose < 0:
		says.text = "%d poses" % row.poses.size()
		return
	var sides := {}
	for track: int in of.parts[pose]:
		var side: String = kinds[track][0]
		if not sides.has(side):
			sides[side] = []
		if not kinds[track][1] in sides[side]:
			sides[side].append(kinds[track][1])
	var texts := sides.keys().map(func(side: String) -> String: return "%s: %s" % [side, ", ".join(sides[side])])
	var bones := []
	for track: int in of.parts[pose]:
		if not _bone(track) in bones:
			bones.append(_bone(track))
	says.text = "Full pose, %d bones" % bones.size() if of.is_whole(pose) else "Half pose: %s" % ", ".join(bones)
	of.tooltip_text = "%s\n%s\n\n%s" % ["Full pose" if of.is_whole(pose) else "Half pose, all other bones just go on", "\n".join(texts), of.tooltip_text]


# ---------- changing it ----------

## Every pose of the row goes from its old moment to its new one, and markers in between go along with the row of all.
func _retime(from: PackedFloat64Array, to: PackedFloat64Array, length: float, of: Row) -> void:
	for track: int in of.tracks:
		if movement.track_is_compressed(track):
			EditorInterface.get_editor_toaster().push_toast("This movement is compressed and cannot be changed")
			return
	var was := _times(movement)
	var now := was.duplicate(true)
	now.length = length
	for track: int in of.tracks:
		var times: PackedFloat64Array = now.keys[track]
		for key in times.size():
			times[key] = Row.moved(times[key], from, to, was.length, length)
		now.keys[track] = times
	for marker: StringName in of.markers if not of.small else {}:
		now.markers[marker] = minf(Row.moved(now.markers[marker], from, to, was.length, length), length)
	_change("Change when poses happen", was, now)


## A moment of the blow alone.
func _mark(marker: StringName, time: float) -> void:
	var was := _times(movement)
	var now := was.duplicate(true)
	now.markers[marker] = time
	_change("Change when the blow hurts", was, now)


## The markers that let him out of a blow can be put where the pointer is, and taken away again.
func _ask(time: float, marker: StringName, of: Row) -> void:
	if movement == null:
		return
	var menu := PopupMenu.new()
	menu.auto_translate_mode = AUTO_TRANSLATE_MODE_DISABLED
	var leaves: Array[StringName] = [&"roll", &"next", &"walk", &"free"]
	for i in leaves.size() if not of.small else 0:
		menu.add_item("%s from here (%s)" % [["Roll", "Next blow", "Walk", "Blow is over"][i], leaves[i]], i)
	var gap := -1
	for i in range(1, row.poses.size()):
		if not of.small and time > row.poses[i - 1] + 0.02 and time < row.poses[i] - 0.02:
			gap = i
	if gap >= 0:
		menu.add_separator()
		menu.add_item("New pose here, straight between the two beside it", leaves.size() + 1)
	if marker in leaves:
		menu.add_separator()
		menu.add_item("Take away %s" % marker, leaves.size())
	if menu.item_count:
		menu.add_separator()
	var wants: Array[StringName] = [&"copy", &"paste", &"delete"]
	var many := "%d poses" % of.chosen.size() if of.chosen.size() > 1 else "pose"
	for i in wants.size():
		menu.add_item([ "Copy %s (Ctrl+C)" % many, "Paste here (Ctrl+V: where the time is)", "Delete %s (Del)" % many][i], 20 + i)
		menu.set_item_disabled(-1, held.is_empty() if i == 1 else of.chosen.is_empty())
	if row.zoom > 1.0:
		menu.add_separator()
		menu.add_item("See all of it", 30)
	menu.id_pressed.connect(func(id: int) -> void:
		if id == 30:
			row.look(0.0, 1.0)
			_looked(row)
			return
		if id >= 20:
			_wanted(wants[id - 20], of, time)
			return
		if id == leaves.size() + 1:
			_straight(time, row.poses[gap - 1], row.poses[gap])
			return
		var was := _times(movement)
		var now := was.duplicate(true)
		if id < leaves.size():
			now.markers[leaves[id]] = time
		else:
			now.markers.erase(marker)
		_change("Change when he can leave the blow", was, now))
	menu.popup_hide.connect(menu.queue_free, CONNECT_DEFERRED)
	add_child(menu)
	menu.position = DisplayServer.mouse_get_position()
	menu.popup()


# ---------- several poses ----------

## Only in one row at a time.
func _chose(of: Row) -> void:
	chosen_in = of.tracks
	chosen_times = of.chosen
	for one: Row in [row] + rows:
		if one != of and one.chosen:
			one.chosen = PackedFloat64Array()
			one.queue_redraw()


func _looked(of: Row) -> void:
	for one: Row in [row] + rows:
		if one != of:
			one.look(of.start, of.zoom)


func _now() -> float:
	var player := _player()
	return player.current_animation_position if player else 0.0


func _wanted(what: StringName, of: Row, time: float) -> void:
	if movement == null:
		return
	match what:
		&"copy":
			_copy(of)
		&"paste":
			_paste(time)
		&"delete":
			_delete(of)


func _copy(of: Row) -> void:
	if of.chosen.is_empty():
		return
	held.clear()
	var first := Array(of.chosen).min()
	for track: int in of.tracks:
		for key in movement.track_get_key_count(track):
			var time := movement.track_get_key_time(track, key)
			if Row._is_in(of.chosen, time):
				held.append([time - first, movement.track_get_path(track), movement.track_get_type(track), movement.track_get_key_value(track, key), movement.track_get_key_transition(track, key)])


## From this moment on. What is there already is replaced, all else stays.
func _paste(time: float) -> void:
	if held.is_empty():
		return
	for pose in row.poses:
		if absf(pose - time) < maxf(0.01, movement.step * 0.75):
			time = pose
			break
	var made: Animation = movement.duplicate(true)
	var strange := {}
	var times := PackedFloat64Array()
	for one: Array in held:
		var track := made.find_track(one[1], one[2])
		if track < 0 or made.track_is_compressed(track):
			strange[one[1]] = true
			continue
		put_key(made, track, time + one[0], one[3], one[4])
		if not Row._is_in(times, time + one[0]):
			times.append(time + one[0])
		made.length = maxf(made.length, time + one[0])
	if strange:
		EditorInterface.get_editor_toaster().push_toast("%d bones have no track in this movement and were left out" % strange.size())
	if times:
		_exchange("Paste poses", made)
		row.chosen = times
		_chose(row)
		_jump(time)


## The last key of a bone stays: without any it would fall back to how the body was modelled.
func _delete(of: Row) -> void:
	if of.chosen.is_empty():
		return
	var made: Animation = movement.duplicate(true)
	var any := false
	for track: int in of.tracks:
		if made.track_is_compressed(track):
			continue
		for key in range(made.track_get_key_count(track) - 1, -1, -1):
			if made.track_get_key_count(track) > 1 and Row._is_in(of.chosen, made.track_get_key_time(track, key)):
				made.track_remove_key(track, key)
				any = true
	if any:
		_exchange("Delete poses", made)


## Two keys at almost the same moment are one pose to the eye, but the curve between them runs wild: so it takes the place of any there.
static func put_key(into: Animation, track: int, at: float, value: Variant, transition := 1.0) -> void:
	if value is Quaternion:
		var before := nearest(into, track, at)
		if before >= 0 and value.dot(into.track_get_key_value(track, before)) < 0.0:
			value = -value
	for key in range(into.track_get_key_count(track) - 1, -1, -1):
		if absf(into.track_get_key_time(track, key) - at) < Row.SAME:
			into.track_remove_key(track, key)
	into.track_insert_key(track, at, value, transition)


func _exchange(what: String, made: Animation) -> void:
	undo.create_action(what, UndoRedo.MERGE_DISABLE, EditorInterface.get_edited_scene_root())
	undo.add_do_method(self, &"copy_over", movement, made)
	undo.add_undo_method(self, &"copy_over", movement, movement.duplicate(true))
	undo.commit_action()


## The curve through the poses carries the swing of a fast blow on past its last pose, so what comes much later hardly shows at first.
## One pose more on the straight way holds it to that.
func _straight(time: float, from: float, to: float) -> void:
	var made: Animation = movement.duplicate(true)
	var share := (time - from) / (to - from)
	for track in movement.get_track_count():
		var a := nearest(movement, track, from)
		var b := nearest(movement, track, to)
		if a < 0 or b != a + 1 or absf(movement.track_get_key_time(track, a) - from) > 0.003 or absf(movement.track_get_key_time(track, b) - to) > 0.003:
			continue # a part of the body that has no key in one of the two
		var first: Variant = movement.track_get_key_value(track, a)
		var last: Variant = movement.track_get_key_value(track, b)
		if first is Quaternion:
			made.track_insert_key(track, time, first.normalized().slerp(last.normalized(), share))
		elif first is Vector3:
			made.track_insert_key(track, time, first.lerp(last, share))
	_exchange("New pose", made)
	_jump(time)


## Godot's own search for the nearest key only finds the one before.
static func nearest(of: Animation, track: int, time: float) -> int:
	var best := -1
	for key in of.track_get_key_count(track):
		if best < 0 or absf(of.track_get_key_time(track, key) - time) < absf(of.track_get_key_time(track, best) - time):
			best = key
	return best


func _mend() -> void:
	var made := _single(movement)
	if made:
		_exchange("Mend doubled keys", made)


## With one key where there were two at almost the same moment, null if there are none. K used to put the new one just before the one
## that was there: so the first has the pose, the last the moment.
static func _single(of: Animation) -> Animation:
	var made: Animation = null
	for track in of.get_track_count():
		if of.track_is_compressed(track) or not of.track_get_type(track) in [Animation.TYPE_ROTATION_3D, Animation.TYPE_POSITION_3D]:
			continue
		for key in range(of.track_get_key_count(track) - 1, 0, -1):
			if of.track_get_key_time(track, key) - of.track_get_key_time(track, key - 1) >= Row.SAME:
				continue
			if made == null:
				made = of.duplicate(true)
			made.track_set_key_value(track, key, made.track_get_key_value(track, key - 1))
			made.track_remove_key(track, key - 1)
	return made


static func copy_over(into: Animation, from: Animation) -> void:
	into.clear()
	into.length = from.length
	into.step = from.step
	into.loop_mode = from.loop_mode
	for track in from.get_track_count():
		from.copy_track(track, into)
	for marker in from.get_marker_names():
		into.add_marker(marker, from.get_marker_time(marker))
		into.set_marker_color(marker, from.get_marker_color(marker))
	into.emit_changed()


## Two markers at one moment: the editor would throw one of them away.
func _apart(markers: Dictionary, length: float) -> void:
	var order := markers.keys()
	order.sort_custom(func(a: StringName, b: StringName) -> bool: return markers[a] < markers[b])
	for i in range(1, order.size()):
		markers[order[i]] = maxf(markers[order[i]], markers[order[i - 1]] + 0.002)
	var most := length
	for i in range(order.size() - 1, -1, -1):
		markers[order[i]] = minf(markers[order[i]], most)
		most = markers[order[i]] - 0.002


func _change(what: String, was: Dictionary, now: Dictionary) -> void:
	_apart(now.markers, now.length)
	undo.create_action(what, UndoRedo.MERGE_DISABLE, EditorInterface.get_edited_scene_root())
	undo.add_do_method(self, &"_put", movement, now)
	undo.add_do_method(movement, &"emit_changed") # so the editor knows that this file has to be saved
	undo.add_undo_method(self, &"_put", movement, was)
	undo.add_undo_method(movement, &"emit_changed")
	undo.commit_action()


func _times(of: Animation) -> Dictionary:
	var keys := []
	for track in of.get_track_count():
		var times := PackedFloat64Array()
		for key in of.track_get_key_count(track):
			times.append(of.track_get_key_time(track, key))
		keys.append(times)
	var markers := {}
	for marker in of.get_marker_names():
		markers[marker] = of.get_marker_time(marker)
	return { length = of.length, keys = keys, markers = markers }


## All keys of a track are taken out and put back at their new moments. Moved one by one they would swallow each other.
func _put(into: Animation, times: Dictionary) -> void:
	into.length = times.length
	for track in mini(into.get_track_count(), times.keys.size()):
		var at: PackedFloat64Array = times.keys[track]
		var count := into.track_get_key_count(track)
		if count != at.size():
			continue
		var same := true
		var held := []
		for key in count:
			same = same and into.track_get_key_time(track, key) == at[key]
			held.append([into.track_get_key_value(track, key), into.track_get_key_transition(track, key)])
		if same:
			continue
		for key in range(count - 1, -1, -1):
			into.track_remove_key(track, key)
		for key in count:
			into.track_insert_key(track, at[key], held[key][0], held[key][1])
	# All out before any goes back: one that comes to where another was would swallow it.
	var colours := {}
	for marker in into.get_marker_names():
		colours[marker] = into.get_marker_color(marker)
		into.remove_marker(marker)
	for marker: StringName in times.markers:
		into.add_marker(marker, times.markers[marker])
		into.set_marker_color(marker, colours.get(marker, Color.WHITE))
