@tool
extends HSplitContainer
## The body from ahead and from his right, side by side, without perspective. They lie over the 3D view and cannot be turned.
## Whatever is pulled there moves only within that view: how near or far it is stays as it was. See "flat" in handles.gd and precise.gd.
## Wheel: nearer. Middle or right button, or W, A, S and D: move both views. F: the whole body again.

signal happened(camera: Camera3D, event: InputEvent)
signal drawn(over: Control, camera: Camera3D)

const TARGET := 19 # the layer of whom the blow is to hit, see DollView.Target.cs: from ahead he would stand in front of the body
const ALL := (1 << 20) - 1
const NAMES := ["Front", "Side, from his right"]

var panes: Array[Control] = [] # what takes the pointer and is drawn on
var eyes: Array[Camera3D] = []
var pointed: Control # the one the pointer is over
var body: Skeleton3D
var middle := Vector3.UP # seen by both, so a hand is at the same height in each
var high := 2.6 # metres from the lower edge to the upper one
var tall := 1.8


func _init(grips := 0) -> void:
	auto_translate_mode = AUTO_TRANSLATE_MODE_DISABLED
	var around := Environment.new()
	around.background_mode = Environment.BG_COLOR
	around.background_color = Color(0.2, 0.21, 0.23)
	around.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	around.ambient_light_color = Color.WHITE
	around.ambient_light_energy = 0.5
	for i in 2:
		var holds := SubViewportContainer.new()
		holds.stretch = true
		holds.size_flags_horizontal = SIZE_EXPAND_FILL
		holds.mouse_filter = MOUSE_FILTER_IGNORE
		add_child(holds)
		var view := SubViewport.new()
		view.msaa_3d = Viewport.MSAA_4X
		view.handle_input_locally = false
		view.gui_disable_input = true
		holds.add_child(view)
		var eye := Camera3D.new()
		eye.projection = Camera3D.PROJECTION_ORTHOGONAL
		eye.near = 0.05
		eye.far = 100.0
		eye.environment = around
		eye.cull_mask = ALL | grips
		if i == 0:
			eye.cull_mask &= ~(1 << TARGET)
		view.add_child(eye)
		eyes.append(eye)
		var pane := Control.new()
		pane.focus_mode = FOCUS_CLICK
		pane.clip_contents = true
		pane.set_anchors_preset(PRESET_FULL_RECT)
		pane.gui_input.connect(_input_of.bind(i))
		pane.mouse_entered.connect(_entered.bind(pane))
		pane.draw.connect(_draw_on.bind(i))
		holds.add_child(pane)
		panes.append(pane)


## From the front and from the side of whoever it is, as large as he is.
func show_body(of: Skeleton3D, size: float) -> void:
	body = of
	tall = size
	fit()


func fit() -> void:
	if is_instance_valid(body):
		middle = body.global_position + Vector3.UP * tall * 0.6
		high = tall * 1.7


func _process(_delta: float) -> void:
	if not is_visible_in_tree() or not is_instance_valid(body):
		return
	var room := get_parent_control()
	position = Vector2.ZERO
	size = room.size
	var stands := body.global_basis.orthonormalized()
	for i in 2:
		var look := stands if i == 0 else stands * Basis(Vector3.UP, -PI / 2)
		eyes[i].size = high
		eyes[i].global_transform = Transform3D(look, middle + look.z * 40.0)
		panes[i].queue_redraw()


func _draw() -> void:
	draw_rect(Rect2(Vector2.ZERO, size), Color(0.1, 0.1, 0.11)) # between the two


func _entered(pane: Control) -> void:
	pointed = pane
	var writes := get_viewport().gui_get_focus_owner()
	if not (writes is LineEdit or writes is TextEdit):
		pane.grab_focus()


func _input_of(event: InputEvent, i: int) -> void:
	var pane := panes[i]
	if event is InputEventMouse:
		pointed = pane
	if event is InputEventPanGesture:
		_move(i, event.delta)
	elif event is InputEventMagnifyGesture:
		_zoom(i, event.position, 1.0 / event.factor)
	elif event is InputEventMouseMotion and event.button_mask & (MOUSE_BUTTON_MASK_MIDDLE | MOUSE_BUTTON_MASK_RIGHT):
		_move(i, -event.relative)
	elif event is InputEventMouseButton and event.button_index in [MOUSE_BUTTON_WHEEL_UP, MOUSE_BUTTON_WHEEL_DOWN]:
		if event.pressed:
			_zoom(i, event.position, 1.0 / 1.1 if event.button_index == MOUSE_BUTTON_WHEEL_UP else 1.1)
	elif event is InputEventKey and event.keycode == KEY_F and event.get_modifiers_mask() == 0:
		if event.pressed:
			fit()
	else:
		happened.emit(eyes[i], event)
		if event is InputEventKey and not event.keycode in [KEY_K, KEY_B, KEY_ESCAPE]:
			return
	pane.accept_event()


## by: pixels the view goes to the right and down.
func _move(i: int, by: Vector2) -> void:
	var metres := high / maxf(panes[i].size.y, 1.0)
	middle += (eyes[i].global_basis.x * by.x - eyes[i].global_basis.y * by.y) * metres


## What is under the pointer stays there.
func _zoom(i: int, at: Vector2, by: float) -> void:
	var was := high
	high = clampf(high * by, tall * 0.1, tall * 12.0)
	_move(i, (at - panes[i].size * 0.5) * (was / high - 1.0))


func _draw_on(i: int) -> void:
	var pane := panes[i]
	if not is_instance_valid(body):
		return
	var feet := eyes[i].unproject_position(body.global_position)
	var faint := Color(1, 1, 1, 0.16)
	pane.draw_line(Vector2(0, feet.y), Vector2(pane.size.x, feet.y), faint)
	pane.draw_line(Vector2(feet.x, 0), Vector2(feet.x, pane.size.y), faint)
	var font := pane.get_theme_default_font()
	pane.draw_string(font, Vector2(10, 10 + font.get_ascent(pane.get_theme_default_font_size())), NAMES[i], HORIZONTAL_ALIGNMENT_LEFT, -1, pane.get_theme_default_font_size(), Color(1, 1, 1, 0.6))
	drawn.emit(pane, eyes[i])
