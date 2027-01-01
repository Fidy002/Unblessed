@tool
extends PanelContainer
## Where the handle that was clicked last is and how it is turned, to be typed. It lies over the lower left of the 3D view.
## Metres from between the feet: X to the side, Y up, Z ahead. Degrees as in the inspector.

const Precise := preload("precise.gd")

var precise: Precise
var body: Skeleton3D
var title: Label
var room: Button
var fields: Array[SpinBox] = [] # X, Y, Z of the place, then of the turn
var places: Array[Control] = []
var angles: Array[Control] = []
var telling := false
var shown: Transform3D


func _init(of: Precise = null) -> void:
	precise = of
	auto_translate_mode = AUTO_TRANSLATE_MODE_DISABLED
	var box := VBoxContainer.new()
	add_child(box)
	var top := HBoxContainer.new()
	box.add_child(top)
	title = Label.new()
	title.size_flags_horizontal = SIZE_EXPAND_FILL
	top.add_child(title)
	room = Button.new()
	room.focus_mode = FOCUS_NONE
	room.tooltip_text = "Whether arrows and rings go by the axes of the room or by those of the bone"
	room.pressed.connect(func() -> void:
		precise.globally = not precise.globally
		_say_room())
	top.add_child(room)
	_say_room()
	var grid := GridContainer.new()
	grid.columns = 4
	box.add_child(grid)
	for row in 2:
		var name := Label.new()
		name.text = ["Place", "Turn"][row]
		grid.add_child(name)
		[places, angles][row].append(name)
		for axis in 3:
			var field := SpinBox.new()
			field.min_value = [-100.0, -360.0][row]
			field.max_value = [100.0, 360.0][row]
			field.step = [0.001, 0.1][row]
			field.custom_arrow_step = [0.01, 1.0][row]
			field.prefix = "XYZ"[axis]
			field.suffix = ["m", "°"][row]
			field.custom_minimum_size.x = 112.0 * EditorInterface.get_editor_scale()
			field.value_changed.connect(_typed.unbind(1))
			grid.add_child(field)
			fields.append(field)
			[places, angles][row].append(field)
	hide()


func _say_room() -> void:
	room.text = "Global" if precise == null or precise.globally else "Local"


func _process(_delta: float) -> void:
	visible = is_instance_valid(body) and precise.is_there(body)
	if not visible:
		return
	var handle: Dictionary = precise.handles.handles_of(body)[precise.chosen]
	title.text = handle.name
	room.visible = not precise.handles.flat # there it is always the two axes of the view
	for one in places:
		one.visible = precise.moves(handle)
	for one in angles:
		one.visible = precise.turns(handle)
	var at := _place()
	if at != shown and not fields.any(func(field: SpinBox) -> bool: return field.get_line_edit().has_focus()):
		_tell(at)
	size = Vector2.ZERO # no larger than it has to be
	if precise.handles.flat: # over his head, his feet are down there
		position = Vector2(10, 34) * EditorInterface.get_editor_scale()
		return
	position = Vector2(10, get_parent_area_size().y - size.y - 10) if get_parent() is Control else position


## From between the feet, as the body looks.
func _place() -> Transform3D:
	return body.global_transform.orthonormalized().affine_inverse() * precise.now(body)


func _tell(at: Transform3D) -> void:
	shown = at
	telling = true
	var turn := at.basis.orthonormalized().get_euler()
	for axis in 3:
		fields[axis].value = at.origin[axis]
		fields[axis + 3].value = rad_to_deg(turn[axis])
	telling = false


## Only what was typed changes, the rest stays as exact as it was.
func _typed() -> void:
	if telling or not is_instance_valid(body):
		return
	var to := shown
	var turn := shown.basis.orthonormalized().get_euler()
	var turned := false
	for axis in 3:
		if absf(fields[axis].value - shown.origin[axis]) > 0.00051:
			to.origin[axis] = fields[axis].value
		if absf(fields[axis + 3].value - rad_to_deg(turn[axis])) > 0.051:
			turn[axis] = deg_to_rad(fields[axis + 3].value)
			turned = true
	if turned:
		to.basis = Basis.from_euler(turn)
	for field in fields:
		field.get_line_edit().release_focus() # so that Ctrl+Z means the pose again
	precise.put(body, body.global_transform.orthonormalized() * to)
	precise.handles.finish(body, false)
	_tell(_place())
