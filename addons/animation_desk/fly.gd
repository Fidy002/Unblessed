@tool
extends Node
## W, A, S and D move the camera of the 3D view the pointer is over, E and Q up and down, Shift faster, without any button held.
## It is the editor's own flying, which it otherwise only does while the right button is down: this holds that button for it.
## With Ctrl or Alt, in a text field or beside the view the keys are what they always were.

const KEYS: Array[Key] = [KEY_W, KEY_A, KEY_S, KEY_D, KEY_Q, KEY_E]

var view: Control # the one it flies in
var at := Vector2.ZERO # where the pointer was
var passing := false # what comes by now was sent from here


func _input(event: InputEvent) -> void:
	if passing:
		return
	if event is InputEventKey:
		if not event.physical_keycode in KEYS or not event.pressed:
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
		if view:
			var looks: bool = event.button_mask & MOUSE_BUTTON_MASK_RIGHT != 0
			if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_RIGHT:
				if not event.pressed:
					_hold.call_deferred(true) # that one has ended the flight, but a key is still down
			elif not looks:
				get_viewport().set_input_as_handled() # the pointer only turns the view with the right button
		else:
			at = event.position


func _process(_delta: float) -> void:
	if view and not KEYS.any(func(key: Key) -> bool: return Input.is_physical_key_pressed(key)):
		_let_go()


func _notification(what: int) -> void:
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


## The 3D view under the pointer, unless a menu is over it or somebody is typing.
func _under() -> Control:
	var writes := get_viewport().gui_get_focus_owner()
	if writes is LineEdit or writes is TextEdit:
		return null
	var hovered := get_viewport().gui_get_hovered_control()
	for i in 4:
		var container: Control = EditorInterface.get_editor_viewport_3d(i).get_parent()
		if container.is_visible_in_tree() and (hovered == null or hovered == container or container.get_parent().is_ancestor_of(hovered)) and container.get_global_rect().has_point(at):
			return container
	return null
