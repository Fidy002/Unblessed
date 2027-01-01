@tool
extends Node
## W, A, S and D move the camera of the 3D view the pointer is over, E and Q up and down, Shift faster, without any button held.
## It is the editor's own flying, which it otherwise only does while the right button is down: this holds that button for it.
## In the 2D view W, A, S and D move the view the same way, Shift faster, and do nothing else there. Q and E keep their tools.
## So they do in the two flat views of the desk.
## With Ctrl or Alt, in a text field or beside the view the keys are what they always were.

const KEYS: Array[Key] = [KEY_W, KEY_A, KEY_S, KEY_D, KEY_Q, KEY_E]
const FLAT: Array[Key] = [KEY_W, KEY_A, KEY_S, KEY_D]
const PACE := 1100.0 # pixels a second in the 2D view, whatever its zoom
const HURRY := 3.0 # times that with Shift
const SOFT := 14.0 # how quickly it gets there and stops, a second

var view: Control # the one it flies in
var at := Vector2.ZERO # where the pointer was
var flats: Array[Control] = [] # the flat views of the desk
var flat: Control # the 2D view that is moved
var drift := Vector2.ZERO # and how fast, in pixels a second
var passing := false # what comes by now was sent from here


func _input(event: InputEvent) -> void:
	if passing:
		return
	if event is InputEventKey:
		if not event.physical_keycode in KEYS or not event.pressed:
			return
		if view == null and event.physical_keycode in FLAT and not (event.ctrl_pressed or event.alt_pressed or event.meta_pressed):
			var there := _flat_under()
			if there:
				flat = there
				get_viewport().set_input_as_handled()
				return
		if view == null:
			if event.ctrl_pressed or event.alt_pressed or event.meta_pressed or Input.get_mouse_button_mask() != 0:
				return
			view = _under()
			if view == null:
				return
			_hold(true)
		get_viewport().set_input_as_handled() # not the tool that has this key
	elif event is InputEventMouse:
		if flat:
			at = event.position
		if view:
			var looks: bool = event.button_mask & MOUSE_BUTTON_MASK_RIGHT != 0
			if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_RIGHT:
				if not event.pressed:
					_hold.call_deferred(true) # that one has ended the flight, but a key is still down
			elif not looks:
				get_viewport().set_input_as_handled() # the pointer only turns the view with the right button
		else:
			at = event.position


func _process(delta: float) -> void:
	if flat:
		_slide(delta)
	if view and not KEYS.any(func(key: Key) -> bool: return Input.is_physical_key_pressed(key)):
		_let_go()


func _notification(what: int) -> void:
	if what in [NOTIFICATION_APPLICATION_FOCUS_OUT, NOTIFICATION_EXIT_TREE]:
		flat = null
		drift = Vector2.ZERO
	if view and what in [NOTIFICATION_APPLICATION_FOCUS_OUT, NOTIFICATION_EXIT_TREE]:
		_let_go()


func _let_go() -> void:
	if not Input.is_mouse_button_pressed(MOUSE_BUTTON_RIGHT): # then it goes on as the editor has it
		_hold(false)
	view = null


func _hold(down: bool) -> void:
	if not is_instance_valid(view):
		return
	var press := InputEventMouseButton.new()
	press.button_index = MOUSE_BUTTON_RIGHT
	press.pressed = down
	press.button_mask = MOUSE_BUTTON_MASK_RIGHT if down else 0
	press.position = at
	press.global_position = at
	passing = true
	view.get_viewport().push_input(press, true)
	passing = false


## Moves the 2D view on, and lets it run out softly once no key is down.
func _slide(delta: float) -> void:
	var way := Vector2.ZERO
	if Input.is_physical_key_pressed(KEY_D): way.x += 1.0
	if Input.is_physical_key_pressed(KEY_A): way.x -= 1.0
	if Input.is_physical_key_pressed(KEY_S): way.y += 1.0
	if Input.is_physical_key_pressed(KEY_W): way.y -= 1.0
	var wanted := way.normalized() * PACE * (HURRY if Input.is_key_pressed(KEY_SHIFT) else 1.0)
	drift = drift.lerp(wanted, 1.0 - exp(-SOFT * delta))
	if not is_instance_valid(flat) or not flat.is_visible_in_tree() or way == Vector2.ZERO and drift.length() < 5.0:
		flat = null
		drift = Vector2.ZERO
		return
	var pan := InputEventPanGesture.new()
	pan.delta = drift * delta
	pan.position = flat.get_global_rect().get_center()
	passing = true
	flat.get_viewport().push_input(pan, true)
	passing = false


func _writes() -> bool:
	var writes := get_viewport().gui_get_focus_owner()
	return writes is LineEdit or writes is TextEdit


## The 2D view, if the pointer is over it, no menu is in between and nobody is typing.
func _flat_under() -> Control:
	if _writes():
		return null
	var container: Control = EditorInterface.get_editor_viewport_2d().get_parent()
	var hovered := get_viewport().gui_get_hovered_control()
	for pane in flats:
		if pane.is_visible_in_tree() and (hovered == null or hovered == pane) and pane.get_global_rect().has_point(at):
			return pane
	if container.is_visible_in_tree() and (hovered == null or hovered == container or container.get_parent().is_ancestor_of(hovered)) and container.get_global_rect().has_point(at):
		return container
	return null


## The 3D view under the pointer, unless a menu is over it or somebody is typing.
func _under() -> Control:
	if _writes():
		return null
	var hovered := get_viewport().gui_get_hovered_control()
	for i in 4:
		var container: Control = EditorInterface.get_editor_viewport_3d(i).get_parent()
		if container.is_visible_in_tree() and (hovered == null or hovered == container or container.get_parent().is_ancestor_of(hovered)) and container.get_global_rect().has_point(at):
			return container
	return null
