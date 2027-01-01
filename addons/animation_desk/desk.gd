@tool
extends EditorPlugin
## Opens one movement of one body, ready to be changed: godot --editor -- --animation=Hero/Walk, or Movesets/Cleaver/Side
## In GDScript, so that it also works where the game has not been built yet.

const WORD := "--animation="
const KEPT := "animation_desk" # where the editor remembers what is not part of the scene
# Where the 3D editor draws what is not part of the scene: bones and frames, and from there on the rings of each of its views.
const GIZMOS := 26
const VIEWS := 4
const FREE := &"free_joints"
const HERO := "res://Art/Hero/Models/Hero.glb"
const Handles := preload("handles.gd")
const PoseBar := preload("pose_bar.gd")
const Precise := preload("precise.gd")
const Numbers := preload("numbers.gd")
const Fly := preload("fly.gd")
const Flat := preload("flat_views.gd")
const Library := preload("pose_library.gd")
const HIT_AREA := "Where the blow hurts, exactly as in the game: all the weapon and the arm that holds it pass through from hit_from to hit_to. It is thicker than the steel: HitThick and HitOver in Data/Weapons"

var bare: Button
var back: Button
var bar: HFlowContainer
var handles: Handles
var precise: Precise # arrows and rings around the handle that was clicked
var numbers: Numbers # and its place and turn, to be typed
var drawn := [] # what they were drawn for last
var poses: PoseBar # the rows of poses in the animation panel
var auto := false
var anew := "" # the movement from which somebody went to look at the one before it
var tip_arm: Button
var wholes: Button # K means the whole body
var whole_on := false # only ever by a click on that button, and never kept: see _forget_wholes
var whole_for := [] # the scene and the movement it was clicked in
var posed := false # the button for the joints was down
var limits: Button # his joints go only as far as those of a man
var made_of: Animation # the movement that is open
var as_played: Animation # and how the game plays it, see human.gd. Null: to be worked out anew
var body: Skeleton3D # the one whose handles are shown
var joints: Button # of the editor: the points on the joints
var taken := -1 # the handle the button went down on
var taken_at: Vector2
var pointer: Vector2
var said := false # a name is on the screen
var doll: OptionButton
var weapon: OptionButton
var white: Button
var hits: Button # where the blow hurts, see DollView.Hits.cs
var target: OptionButton # whom it is to hit
var pulls := false # the target is being moved
var pulled_by := Vector3.ZERO # where on the ring, seen from his feet
var needs: Button # what each weapon has and lacks
var flat: Flat # from ahead and from the side, over the 3D view
var flat_on: Button
var flat_shows: Array[Button] = [] # which of them
var library: Button # poses to begin with
var owns: Button # movements for one class, weapon or foe alone
var chosen := "" # the weapon somebody picked; it stays for as long as it goes with the movement
var armed := " " # the movement the list of weapons was made for
var view: Node3D # the doll and its weapon, see DollView.cs. Never saved with the scene
var stands: Array[Transform3D] = [] # where the bones of a doll with its own stature were last


func _enter_tree() -> void:
	var fly := Fly.new()
	add_child(fly)
	bare = Button.new()
	bare.toggle_mode = true
	bare.theme_type_variation = &"FlatButton"
	bare.icon = EditorInterface.get_editor_theme().get_icon(&"GuiVisibilityVisible", &"EditorIcons")
	bare.tooltip_text = "Show the body alone, without bones, joints, rings and frame"
	bare.shortcut = Shortcut.new()
	var key := InputEventKey.new()
	key.keycode = KEY_G
	bare.shortcut.events = [key]
	bare.toggled.connect(_strip)
	back = Button.new()
	back.theme_type_variation = &"FlatButton"
	back.icon = EditorInterface.get_editor_theme().get_icon(&"UndoRedo", &"EditorIcons")
	back.text = "Original"
	back.tooltip_text = "Put this one movement back to how it was before its poses were thinned out. Ctrl+Z takes that back. With one that is made anew: look at the one before it, and once more to go back"
	back.pressed.connect(_restore)
	EditorInterface.get_selection().selection_changed.connect(_hold_joints)
	handles = Handles.new()
	handles.pulled.connect(_pulled)
	add_node_3d_gizmo_plugin(handles)
	EditorInterface.get_editor_viewport_3d(0).add_child(handles.grips)
	precise = Precise.new(handles)
	numbers = Numbers.new(precise)
	EditorInterface.get_editor_viewport_3d(0).get_parent().get_parent().add_child(numbers)
	flat = Flat.new(1 << Handles.LAYER)
	flat.hide()
	flat.happened.connect(_forward_3d_gui_input)
	flat.drawn.connect(_draw_over_flat)
	EditorInterface.get_editor_viewport_3d(0).get_parent().get_parent().get_parent().add_child(flat)
	fly.flats = flat.panes
	poses = PoseBar.new(get_undo_redo())
	_place_poses()
	bar = HFlowContainer.new()
	var rows := EditorInterface.get_editor_viewport_3d(0) as Node
	while rows and rows.get_class() != "Node3DEditor":
		rows = rows.get_parent()
	if rows and rows.get_child(0) is VBoxContainer: # a row of its own, which breaks where the window ends
		rows.get_child(0).add_child(bar)
		rows.get_child(0).move_child(bar, 1)
	else:
		add_control_to_container(CONTAINER_SPATIAL_EDITOR_MENU, bar)
	bar.add_child(bare)
	bar.add_child(back)
	_switch("rig", "Rig", "Frames to move hips, hands and feet, rings to turn chest and head, the ring on the ground for the whole body. Click one for its arrows, rings and numbers, and for what belongs to it: with a hand its elbow and shoulder, with the chest each part of the back. Shift is ten times as fine, Ctrl goes in steps. Ctrl while pulling a frame turns it", handles.on, _show_handles)
	flat_on = _switch("flat_views", "2D posing", "See the body from ahead, from the side and from above at once, without perspective. Whatever is pulled moves only within that view, how near or far it is stays as it was. The views cannot be turned: the wheel goes nearer, W, A, S, D or the middle button move them, F shows the whole body", _kept("flat_views", false), func(yes: bool) -> void: _keep("flat_views", yes))
	for i in Flat.SHORT.size():
		var what := "flat_" + String(Flat.SHORT[i]).to_lower()
		var shows := _switch(what, Flat.SHORT[i], ["The view from ahead", "The view from his right", "The view from above, to twist hips and chest"][i] + ". The last one cannot be hidden", _kept(what, true), func(yes: bool) -> void:
			if flat.show_view(i, yes):
				_keep(what, yes)
			else:
				flat_shows[i].set_pressed_no_signal(true))
		shows.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
		shows.hide()
		flat_shows.append(shows)
		flat.show_view(i, shows.button_pressed)
	handles.everything = _kept("all_handles", false)
	_switch("all_handles", "All handles", "Show every handle at once, not only the main ones and what belongs to the one you clicked", handles.everything, func(yes: bool) -> void:
		handles.everything = yes
		_keep("all_handles", yes)
		if is_instance_valid(body):
			body.update_gizmos())
	limits = _switch("human_joints", "Human joints", "On: elbows, knees, wrists, shoulders, neck and back stop where those of a man do, and between two poses no limb takes a way he could not. Your poses stay as they are. Off: for this movement everything goes, and the engine's shortest way counts. It is kept with the movement. The values are in Data/Human.tres", true, _set_limits)
	_switch("fingers", "Fingers", "Show handles for the fingers as well", handles.fingers, _show_fingers)
	_switch("hold_feet", "Hold feet", "Feet stay where they are while hips or back are moved", handles.hold_feet, func(yes: bool) -> void: handles.hold_feet = yes)
	_switch("hold_hands", "Hold hands", "Hands stay where they are while hips or back are moved", handles.hold_hands, func(yes: bool) -> void: handles.hold_hands = yes)
	_switch("both_hands", "Both hands", "The other hand stays on the weapon and goes along with the one that is pulled", handles.both_hands, func(yes: bool) -> void: handles.both_hands = yes)
	handles.tip_arm = _kept("tip_arm", false)
	tip_arm = _switch("tip_arm", "Tip: whole arm", "On: the green ball at the tip of the weapon takes the whole arm along, and the tip lands where it is pulled. Off: the hand stays where it is and only the wrist turns. B in the 3D view changes it, also while pulling", handles.tip_arm, func(yes: bool) -> void:
		handles.tip_arm = yes
		_keep("tip_arm", yes))
	_switch("auto_key", "Auto key", "Whatever is pulled is put into the movement at once, at the moment the timeline is at", auto, func(yes: bool) -> void: auto = yes)
	wholes = _switch("whole_poses", "Whole poses", "For a movement made from nothing: K always sets all bones, so no pose changes when a later one is made. Off, only those you have changed. It is always off until you click it, and off again with the next movement", false, _set_wholes)
	var whole := Button.new()
	whole.theme_type_variation = &"FlatButton"
	whole.icon = EditorInterface.get_editor_theme().get_icon(&"Key", &"EditorIcons")
	whole.text = "Key pose (K)"
	whole.tooltip_text = "Put what you have changed into the movement, at the moment the timeline is at. Bones you have not touched get no key. Shift+K keys them all"
	whole.pressed.connect(_key_pose)
	bar.add_child(whole)
	library = Button.new()
	library.theme_type_variation = &"FlatButton"
	library.text = "Poses"
	library.icon = _icon("poses")
	library.tooltip_text = "Poses to begin with: keep the one he is in, or click one to put it into the movement where the timeline is. Those of every movement can be taken as well"
	library.pressed.connect(_show_library)
	bar.add_child(library)
	doll = _list("body", "Who is seen: the hero, the white jointed mannequin, or the mannequin in the stature of a class. The movement stays the same and is always that of the hero, also when it is changed on a class", func(_at: int) -> void: _wear())
	weapon = _list("weapon", "What is in the hands. It goes with the movement that is open: offered are the weapons that play it, or all where it belongs to none. The mannequins hold white stand-ins", func(at: int) -> void:
		chosen = weapon.get_item_metadata(at)
		view.Hold(chosen))
	needs = Button.new()
	needs.theme_type_variation = &"FlatButton"
	needs.text = "Weapon moves"
	needs.icon = _icon("weapon_moves")
	needs.tooltip_text = "Every movement the game asks of each weapon: which it has, which it borrows and which are missing. Click one to open it"
	needs.pressed.connect(_show_needs)
	bar.add_child(needs)
	owns = Button.new()
	owns.theme_type_variation = &"FlatButton"
	owns.text = "Own versions"
	owns.icon = _icon("own_versions")
	owns.tooltip_text = "Movements only for one class, one weapon or against one foe: open those there are, or make one of the movement that is open"
	owns.pressed.connect(_show_owns)
	bar.add_child(owns)
	white = _switch("white_weapons", "White weapons", "Show the white stand-ins in place of the weapons", true, func(yes: bool) -> void: if is_instance_valid(view): view.White(yes))
	hits = _switch("hit_area", "Hit area", HIT_AREA, _kept("hits", true), func(yes: bool) -> void:
		_keep("hits", yes)
		if is_instance_valid(view):
			view.ShowHits(yes)
		target.visible = yes and hits.visible)
	target = _list("target", "Whom the blow is to hit, as large as in the game. Pull the green ring at the feet to move him. The game carries whoever strikes forward, here the target comes closer by that step instead", func(_at: int) -> void: _face())
	EditorInterface.get_selection().selection_changed.connect(_to_skeleton)
	scene_changed.connect(_scene_changed)
	_scene_changed.call_deferred(EditorInterface.get_edited_scene_root())

	for arg in OS.get_cmdline_user_args():
		if arg.begins_with(WORD):
			_open.call_deferred(arg.trim_prefix(WORD))


func _exit_tree() -> void:
	if bare == null:
		return # this file was replaced while an older one was running
	EditorInterface.get_selection().selection_changed.disconnect(_hold_joints)
	EditorInterface.get_selection().selection_changed.disconnect(_to_skeleton)
	_show_frame(true)
	_listen(null)
	scene_changed.disconnect(_scene_changed)
	_strip(false)
	_look(null)
	_follow(null)
	remove_node_3d_gizmo_plugin(handles)
	handles.grips.queue_free()
	numbers.queue_free()
	flat.queue_free()
	bar.queue_free()
	if poses:
		if poses.switch == null:
			remove_control_from_container(CONTAINER_SPATIAL_EDITOR_BOTTOM, poses)
		poses.move_out()
		poses.queue_free()


## The panel for animations may only come into the window once a movement is opened, so this is tried again then.
func _place_poses() -> void:
	if not poses.switch and not poses.move_in() and not poses.get_parent():
		add_control_to_container(CONTAINER_SPATIAL_EDITOR_BOTTOM, poses)


# ---------- handles ----------

func _icon(name: String) -> Texture2D:
	var path := "res://addons/animation_desk/icons/%s.svg" % name
	return load(path) if ResourceLoader.exists(path) else null # not imported yet: the text is enough


func _switch(icon: String, text: String, tip: String, now: bool, does: Callable) -> Button:
	var button := Button.new()
	button.toggle_mode = true
	button.theme_type_variation = &"FlatButton"
	button.text = text
	button.tooltip_text = tip
	button.button_pressed = now
	button.icon = _icon(icon)
	var look := EditorInterface.get_editor_theme()
	var on := look.get_color(&"accent_color", &"Editor")
	for state in ["font_pressed_color", "font_hover_pressed_color", "icon_pressed_color", "icon_hover_pressed_color"]:
		button.add_theme_color_override(state, on)
	button.add_theme_color_override(&"icon_normal_color", Color(1, 1, 1, 0.6))
	button.add_theme_color_override(&"font_color", look.get_color(&"font_color", &"Editor") * Color(1, 1, 1, 0.7))
	button.toggled.connect(does)
	bar.add_child(button)
	return button


## Whatever moves the bones, the timeline or a hand, the handles go along.
func _follow(now: Skeleton3D) -> void:
	if is_instance_valid(body) and body.pose_updated.is_connected(body.update_gizmos):
		body.pose_updated.disconnect(body.update_gizmos)
	body = now
	numbers.body = body
	precise.chosen = -1
	if body:
		_ask_for_handles()
		body.pose_updated.connect(body.update_gizmos)
		body.update_gizmos()


## The editor gives a node its gizmos once, when it comes into the tree. If this plugin was switched on later, it has to do so again.
func _ask_for_handles() -> void:
	for gizmo in body.get_gizmos():
		if gizmo is EditorNode3DGizmo and gizmo.get_plugin() == handles:
			return
	body.clear_gizmos()
	get_tree().call_group(&"_spatial_editor_group", &"_request_gizmo", body)


func _show_handles(yes: bool) -> void:
	handles.on = yes
	if not is_instance_valid(body):
		return
	_show_joints()
	body.update_gizmos()


func _show_fingers(yes: bool) -> void:
	handles.fingers = yes
	if is_instance_valid(body):
		body.update_gizmos()


func _handles(object: Object) -> bool:
	return handles != null and handles.pulls(object)


## A click beside the handles does not choose something else, and K puts what was changed into the movement.
func _forward_3d_gui_input(camera: Camera3D, event: InputEvent) -> int:
	if _is_precise(camera, event):
		update_overlays()
		return AFTER_GUI_INPUT_STOP
	if _pulls_target(camera, event):
		return AFTER_GUI_INPUT_STOP
	if not is_instance_valid(body) or not handles.on or not body in EditorInterface.get_selection().get_selected_nodes():
		return AFTER_GUI_INPUT_PASS
	if event is InputEventKey:
		if event.keycode == KEY_ESCAPE and handles.held >= 0:
			handles.let_go(body, true)
			taken = -1
			return AFTER_GUI_INPUT_STOP
		if event.keycode == KEY_B and event.get_modifiers_mask() == 0:
			if event.pressed and not event.echo:
				tip_arm.button_pressed = not tip_arm.button_pressed
			return AFTER_GUI_INPUT_STOP
		if event.keycode == KEY_K and event.get_modifiers_mask() in [0, KEY_MASK_SHIFT]:
			if event.pressed and not event.echo:
				_key_pose(event.shift_pressed)
			return AFTER_GUI_INPUT_STOP
	elif event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if event.pressed:
			taken = -1
			taken = handles.pick(body, camera, event.position)
			taken_at = event.position
			precise.chosen = taken
			handles.chosen = taken
			body.update_gizmos()
			update_overlays()
		else:
			taken = -1
			if handles.held >= 0:
				handles.let_go(body, false)
		return AFTER_GUI_INPUT_STOP
	elif event is InputEventMouseMotion:
		if taken >= 0 and event.button_mask & MOUSE_BUTTON_MASK_LEFT:
			if handles.held < 0 and event.position.distance_to(taken_at) > 4.0:
				handles.take(body, camera, taken_at, taken)
			if handles.held >= 0:
				handles.drag(body, event.position, event.ctrl_pressed)
				update_overlays()
			return AFTER_GUI_INPUT_STOP
		var over := handles.pick(body, camera, event.position) if event.button_mask == 0 else -1
		pointer = event.position
		if over != handles.hovered:
			handles.hovered = over
			body.update_gizmos()
		if over >= 0 or said:
			update_overlays()
	return AFTER_GUI_INPUT_CUSTOM


## The arrows, squares and rings go before everything else that is under the pointer.
func _is_precise(camera: Camera3D, event: InputEvent) -> bool:
	var pulls: bool = precise.held[0] != Precise.NONE
	if event is InputEventKey and event.keycode == KEY_ESCAPE and pulls:
		precise.let_go(body, true)
		return true
	if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if event.pressed:
			return precise.take(body, camera, event.position)
		if pulls:
			precise.let_go(body, false)
			return true
	elif event is InputEventMouseMotion:
		if pulls:
			precise.drag(body, camera, event.position, event.shift_pressed, event.ctrl_pressed)
			return true
		var now: Array = precise.pick(body, camera, event.position) if event.button_mask == 0 and handles.held < 0 else [Precise.NONE, 0]
		if now != precise.over:
			precise.over = now
			update_overlays()
		if now[0] != Precise.NONE:
			if handles.hovered >= 0:
				handles.hovered = -1
				body.update_gizmos()
			return true
	return false


## By the ring at his feet, over the ground.
func _pulls_target(camera: Camera3D, event: InputEvent) -> bool:
	if not is_instance_valid(view) or not event is InputEventMouse or not pulls and not view.HasTarget():
		return false
	var feet: Vector3 = view.Feet()
	if event is InputEventMouseButton and event.button_index == MOUSE_BUTTON_LEFT:
		if event.pressed:
			var there: Variant = Plane(Vector3.UP, feet.y).intersects_ray(camera.project_ray_origin(event.position), camera.project_ray_normal(event.position))
			pulls = there != null and feet.distance_to(there) < view.Wide() and not (handles.on and handles.pick(body, camera, event.position) >= 0)
			pulled_by = there - feet if pulls else Vector3.ZERO
			return pulls
		if pulls:
			pulls = false
			_keep("target_place", view.Place())
			return true
	elif pulls and event is InputEventMouseMotion:
		var ground: Variant = Plane(Vector3.UP, feet.y).intersects_ray(camera.project_ray_origin(event.position), camera.project_ray_normal(event.position))
		if ground != null:
			view.MoveTo(ground - pulled_by)
		return true
	return false


## The two flat views in place of the one in space, or back.
func _show_flat(yes: bool) -> void:
	if yes and flat.body != body:
		handles.handles_of(body)
		flat.show_body(body, handles.tall[body.get_instance_id()] * body.global_basis.get_scale().y)
	if yes == flat.visible:
		return
	if handles.held >= 0:
		handles.let_go(body, true)
	if precise.held[0] != Precise.NONE:
		precise.let_go(body, true)
	taken = -1
	flat.visible = yes
	for shows in flat_shows:
		shows.visible = yes
	handles.flat = yes
	numbers.reparent(flat if yes else EditorInterface.get_editor_viewport_3d(0).get_parent().get_parent(), false)
	update_overlays()


func _draw_over_flat(over: Control, camera: Camera3D) -> void:
	if is_instance_valid(body) and handles.on and handles.held < 0:
		precise.draw(over, body, camera)
	if flat.pointed == over:
		_draw_name(over)


func _forward_3d_draw_over_viewport(over: Control) -> void:
	if is_instance_valid(body) and handles.on and handles.held < 0:
		for i in VIEWS:
			var view := EditorInterface.get_editor_viewport_3d(i)
			if view.get_parent().get_parent().is_ancestor_of(over):
				precise.draw(over, body, view.get_camera_3d())
	_draw_name(over)


## The name of what is under the pointer.
func _draw_name(over: Control) -> void:
	said = is_instance_valid(body) and handles.on and handles.hovered >= 0 and handles.held < 0
	if not said:
		return
	var font := over.get_theme_default_font()
	var size := over.get_theme_default_font_size()
	var name: String = handles.handles_of(body)[handles.hovered].name
	var at := pointer + Vector2(18, -10)
	var room := font.get_string_size(name, HORIZONTAL_ALIGNMENT_LEFT, -1, size)
	over.draw_rect(Rect2(at + Vector2(-6, -font.get_ascent(size) - 3), room + Vector2(12, 6)), Color(0, 0, 0, 0.7))
	over.draw_string(font, at, name, HORIZONTAL_ALIGNMENT_LEFT, -1, size)


## Something was pulled: one step to undo, and with "Auto key" the keys are part of it.
func _pulled(it: Skeleton3D, was: Array[Transform3D]) -> void:
	var undo := get_undo_redo()
	undo.create_action("Pull the body into a pose", UndoRedo.MERGE_DISABLE, it)
	_stand(undo, it, was)
	var made := _keyed() if auto and _is_open() else null
	if made:
		_add(undo, made)
	undo.commit_action()


## The body as it is now, and back to how it was.
func _stand(undo: EditorUndoRedoManager, it: Skeleton3D, was: Array[Transform3D]) -> void:
	for bone in it.get_bone_count():
		var now := it.get_bone_pose(bone)
		if not now.origin.is_equal_approx(was[bone].origin):
			undo.add_do_method(it, &"set_bone_pose_position", bone, now.origin)
			undo.add_undo_method(it, &"set_bone_pose_position", bone, was[bone].origin)
		if not now.basis.is_equal_approx(was[bone].basis):
			undo.add_do_method(it, &"set_bone_pose_rotation", bone, now.basis.get_rotation_quaternion())
			undo.add_undo_method(it, &"set_bone_pose_rotation", bone, was[bone].basis.get_rotation_quaternion())


# ---------- poses to begin with ----------

func _show_library() -> void:
	if not is_instance_valid(body):
		return
	var open := String(_player().assigned_animation) if _is_open() else ""
	var held: String = weapon.get_selected_metadata() if weapon.visible and weapon.selected >= 0 else ""
	var panel := Library.new(body, _player(), view if is_instance_valid(view) else null, held, open, _player().current_animation_position if open else 0.0)
	panel.wanted.connect(_put_pose)
	panel.popup_hide.connect(panel.queue_free)
	bar.add_child(panel)
	var scale := EditorInterface.get_editor_scale()
	panel.popup(Rect2i(Vector2i(library.get_screen_position() + Vector2(0, library.size.y)), Vector2i(Vector2(780, 620) * scale)))


## Every bone gets a key where the timeline is, so this pose stays as it is whatever comes before and after it.
func _put_pose(pose: Resource, name: String) -> void:
	if not _is_open():
		EditorInterface.get_editor_toaster().push_toast("Open a movement in the animation panel first")
		return
	var was: Array[Transform3D] = []
	for bone in body.get_bone_count():
		was.append(body.get_bone_pose(bone))
	pose.put(body)
	var now := _player().get_animation(_player().assigned_animation)
	var made: Animation = now.duplicate(true)
	var at := _moment(now)
	var there := EditorInterface.get_edited_scene_root().get_path_to(body)
	for bone in body.get_bone_count():
		var path := NodePath("%s:%s" % [there, body.get_bone_name(bone)])
		var rest := body.get_bone_rest(bone)
		var turn := body.get_bone_pose_rotation(bone).normalized()
		if now.find_track(path, Animation.TYPE_ROTATION_3D) >= 0 or turn.angle_to(rest.basis.get_rotation_quaternion()) > 0.002:
			_key(made, path, Animation.TYPE_ROTATION_3D, at, turn, rest.basis.get_rotation_quaternion())
		var place := body.get_bone_pose_position(bone)
		if now.find_track(path, Animation.TYPE_POSITION_3D) >= 0 or place.distance_to(rest.origin) > 0.0005:
			_key(made, path, Animation.TYPE_POSITION_3D, at, place, rest.origin)
	var undo := get_undo_redo()
	undo.create_action("Put the pose %s" % name, UndoRedo.MERGE_DISABLE, body)
	_stand(undo, body, was)
	_add(undo, made)
	undo.commit_action()


func _key_pose(whole := false) -> void:
	if not _is_open():
		EditorInterface.get_editor_toaster().push_toast("Open a movement in the animation panel first")
		return
	var made := _keyed(whole)
	if made == null:
		EditorInterface.get_editor_toaster().push_toast("Nothing is different from the movement here. Shift+K keys the whole pose")
		return
	var undo := get_undo_redo()
	undo.create_action("Key pose", UndoRedo.MERGE_DISABLE, body)
	_add(undo, made)
	undo.commit_action()


func _player() -> AnimationPlayer:
	var root := EditorInterface.get_edited_scene_root()
	return root.get_node_or_null("Animations") as AnimationPlayer if root else null


func _is_open() -> bool:
	var player := _player()
	return is_instance_valid(body) and player != null and player.has_animation(player.assigned_animation) and player.assigned_animation != "RESET"


func _is_whole() -> bool:
	return whole_on and _is_open()


func _set_wholes(yes: bool) -> void:
	whole_on = yes


## Another scene, another movement or going into the pose mode anew: it is off again.
func _forget_wholes() -> void:
	var player := _player()
	var now := [EditorInterface.get_edited_scene_root(), player.assigned_animation if player else &""]
	var poses_now := is_instance_valid(joints) and joints.button_pressed
	if now != whole_for or poses_now and not posed:
		whole_on = false
	whole_for = now
	posed = poses_now


func _set_limits(yes: bool) -> void:
	if not _is_open():
		return
	var now := _player().get_animation(_player().assigned_animation)
	if yes:
		now.remove_meta(FREE)
	else:
		now.set_meta(FREE, true)
	now.emit_changed()
	_player().seek(_player().current_animation_position, true)


# ---------- between two poses ----------

## The movement as the game plays it. Mostly the one that is open itself.
func _played() -> Animation:
	var player := _player()
	if player == null or not player.has_animation(player.assigned_animation) or not is_instance_valid(body) or not limits.visible:
		return null
	var now := player.get_animation(player.assigned_animation)
	if now != made_of:
		_listen(now)
	if as_played == null:
		as_played = load(Handles.HUMAN).played(now, body)
	return as_played


func _listen(to: Animation) -> void:
	if made_of and made_of.changed.is_connected(_forget_played):
		made_of.changed.disconnect(_forget_played)
	made_of = to
	as_played = null
	if made_of:
		made_of.changed.connect(_forget_played)


func _forget_played() -> void:
	as_played = null


## The editor has put the body where the movement has it at this moment. Limbs that go another way in the game do so here as well.
func _go_as_played() -> void:
	var now := _played()
	if now == null or not now.has_meta(&"held") or not handles.before.is_empty() or _player().current_animation == "":
		return
	var there := EditorInterface.get_edited_scene_root().get_path_to(body)
	for bone: int in now.get_meta(&"held"):
		var track := now.find_track(NodePath("%s:%s" % [there, body.get_bone_name(bone)]), Animation.TYPE_ROTATION_3D)
		body.set_bone_pose_rotation(bone, now.rotation_track_interpolate(track, _player().current_animation_position))


func _add(undo: EditorUndoRedoManager, made: Animation) -> void:
	var now := _player().get_animation(_player().assigned_animation)
	undo.add_do_method(self, &"_put", now, made)
	undo.add_do_method(now, &"emit_changed") # so the editor knows that this file has to be saved
	undo.add_undo_method(self, &"_put", now, now.duplicate(true))
	undo.add_undo_method(now, &"emit_changed")


## Where the timeline is, or the pose that is right beside it.
func _moment(now: Animation) -> float:
	var shown := _player().current_animation_position
	var at := shown
	if now.loop_mode == Animation.LOOP_LINEAR and at > now.length - 0.01:
		at = 0.0 # its end is its beginning
	var least := maxf(0.01, now.step * 0.75) # the timeline of the editor stops up to half a step beside a pose
	for track in now.get_track_count():
		var key := PoseBar.nearest(now, track, shown)
		if key >= 0 and absf(now.track_get_key_time(track, key) - shown) < least:
			least = absf(now.track_get_key_time(track, key) - shown)
			at = now.track_get_key_time(track, key)
	return at


## The movement with keys for the bones that are not where it has them at this moment. All others are left alone.
## Close to a pose that is there the keys go into that one. whole: every bone that moves gets one. Null: nothing to key.
func _keyed(whole := false) -> Animation:
	var now := _player().get_animation(_player().assigned_animation)
	var made: Animation = now.duplicate(true)
	var shown := _player().current_animation_position
	var at := _moment(now)
	var stands := _played() # what he stands in while nobody has pulled him
	if stands == null:
		stands = now
	var there := EditorInterface.get_edited_scene_root().get_path_to(body)
	var any := false
	var always := _is_whole()
	for bone in body.get_bone_count():
		var path := NodePath("%s:%s" % [there, body.get_bone_name(bone)])
		var rest := body.get_bone_rest(bone)
		var turn := body.get_bone_pose_rotation(bone).normalized()
		var track := now.find_track(path, Animation.TYPE_ROTATION_3D)
		var was: Quaternion = stands.rotation_track_interpolate(track, shown) if track >= 0 and now.track_get_key_count(track) > 0 else rest.basis.get_rotation_quaternion()
		if turn.angle_to(was) > 0.002 or track >= 0 and (always or whole and now.track_get_key_count(track) > 1):
			_key(made, path, Animation.TYPE_ROTATION_3D, at, turn, rest.basis.get_rotation_quaternion())
			any = true
		var place := body.get_bone_pose_position(bone)
		track = now.find_track(path, Animation.TYPE_POSITION_3D)
		var stood: Vector3 = now.position_track_interpolate(track, shown) if track >= 0 and now.track_get_key_count(track) > 0 else rest.origin
		if place.distance_to(stood) > 0.0005 or track >= 0 and (always or whole and now.track_get_key_count(track) > 1):
			_key(made, path, Animation.TYPE_POSITION_3D, at, place, rest.origin)
			any = true
	return made if any else null


## A bone that had no key at all also gets one at the beginning, as it stood until now. Otherwise it would hold the new pose all along.
func _key(movement: Animation, path: NodePath, type: Animation.TrackType, at: float, value: Variant, rest: Variant) -> void:
	var track := movement.find_track(path, type)
	if track < 0:
		track = movement.add_track(type)
		movement.track_set_path(track, path)
		movement.track_set_interpolation_type(track, Animation.INTERPOLATION_CUBIC)
		movement.track_set_interpolation_loop_wrap(track, movement.loop_mode == Animation.LOOP_LINEAR)
	if movement.track_get_key_count(track) == 0:
		if at > 0.0:
			movement.track_insert_key(track, 0.0, rest)
		for pose in poses.row.poses if _is_whole() else PackedFloat64Array():
			PoseBar.put_key(movement, track, pose, rest)
	PoseBar.put_key(movement, track, at, value)


func _list(icon: String, tip: String, does: Callable) -> OptionButton:
	var list := OptionButton.new()
	list.flat = true
	list.set_meta(&"icon", _icon(icon))
	list.tooltip_text = tip
	list.item_selected.connect(does)
	bar.add_child(list)
	return list


## Puts a doll and weapons over the body of this scene. Only what is drawn changes: nothing of it gets into the scene or its file.
func _look(root: Node) -> void:
	if is_instance_valid(view):
		view.Leave()
	view = null
	handles.seen = null
	for shown: Control in [doll, weapon, white, needs, hits, target, owns, limits]:
		shown.visible = false
	var hero := body != null and body.owner != null and body.owner.scene_file_path == HERO
	limits.visible = hero and ResourceLoader.exists(Handles.HUMAN)
	_listen(null)
	if root and hero and not root.get_node("Animations").mixer_applied.is_connected(_go_as_played):
		root.get_node("Animations").mixer_applied.connect(_go_as_played)
	if root == null or body == null or not hero and root.name != &"Movesets":
		return
	var script: Script = load("res://addons/animation_desk/DollView.cs")
	if script == null or not script.can_instantiate():
		return # the game has not been built yet: then the scene is seen as it is
	view = script.new()
	EditorInterface.get_editor_viewport_3d(0).add_child(view)
	view.Follow(body, root.get_node("Animations"), hero)
	var was := doll.get_item_text(doll.selected) if doll.selected >= 0 else "Mannequin"
	_fill(doll, view.Dolls(), was)
	armed = " "
	doll.visible = hero
	needs.visible = hero
	owns.visible = hero
	if hero:
		_adopt()
	weapon.visible = true
	white.visible = not hero
	view.White(white.button_pressed)
	poses.view = view
	if hero:
		_wear()
		_fill(target, view.Targets(), _kept("target", ""))
		hits.visible = true
		target.visible = hits.button_pressed
		view.ShowHits(hits.button_pressed)
		_face()


func _face() -> void:
	var name := target.get_item_text(target.selected)
	_keep("target", name)
	view.Face(name, _kept("target_place", Vector2(0, 2)))


func _kept(what: String, otherwise: Variant) -> Variant:
	return EditorInterface.get_editor_settings().get_project_metadata(KEPT, what, otherwise)


func _keep(what: String, value: Variant) -> void:
	EditorInterface.get_editor_settings().set_project_metadata(KEPT, what, value)


func _fill(list: OptionButton, names: PackedStringArray, chosen: String) -> void:
	list.clear()
	for one in names:
		list.add_icon_item(list.get_meta(&"icon"), one)
	list.select(maxi(0, names.find(chosen)))


# ---------- weapons ----------

func _process(_delta: float) -> void:
	_show_flat(flat_on.button_pressed and is_instance_valid(body))
	_forget_wholes()
	wholes.disabled = not _is_open()
	wholes.set_pressed_no_signal(_is_whole())
	handles.free = _is_open() and _player().get_animation(_player().assigned_animation).get_meta(FREE, false)
	limits.disabled = not _is_open()
	limits.set_pressed_no_signal(not handles.free)
	_show_frame(not bare.button_pressed and not (is_instance_valid(body) and handles.on and body in EditorInterface.get_selection().get_selected_nodes()))
	handles.grips.visible = not bare.button_pressed
	# The arrows are drawn over the view: anew whenever it or the pose has moved.
	var now := []
	if is_instance_valid(body) and precise.is_there(body):
		now = [precise.now(body), precise.globally, precise.chosen]
		for i in VIEWS:
			var camera := EditorInterface.get_editor_viewport_3d(i).get_camera_3d()
			now.append_array([camera.global_transform, camera.fov, camera.size])
	if now != drawn:
		drawn = now
		update_overlays()
	if not is_instance_valid(view):
		return
	var told: String = HIT_AREA if view.Told == "" else HIT_AREA + "\n\n" + view.Told
	if hits.tooltip_text != told:
		hits.tooltip_text = told
	var player := _player()
	if player and player.assigned_animation != armed and player.assigned_animation != &"RESET":
		_arm(player.assigned_animation)


## The weapon follows the movement.
func _arm(movement: String) -> void:
	armed = movement
	_place_poses()
	weapon.clear()
	var at := 0
	for one: String in view.Weapons(movement):
		var lacks: int = view.Needs(one).filter(func(need: Dictionary) -> bool: return need.state == "Missing").size()
		weapon.add_icon_item(weapon.get_meta(&"icon"), "%s (%d missing)" % [one, lacks] if lacks else one)
		weapon.set_item_metadata(weapon.item_count - 1, one)
		if one == chosen:
			at = weapon.item_count - 1
	weapon.select(at)
	# One that belongs to a class is seen on its doll.
	var of: String = view.Whose(movement)["class"]
	for i in doll.item_count:
		if of and doll.get_item_text(i) == of and i != doll.selected:
			doll.select(i)
			_wear()
	view.Hold(weapon.get_item_metadata(at))


func _show_needs() -> void:
	var held: String = weapon.get_selected_metadata()
	if held not in view.Armoury():
		held = view.Armoury()[0]
	var panel := PopupPanel.new()
	var tree := Tree.new()
	tree.columns = 3
	tree.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	tree.hide_root = true
	tree.column_titles_visible = true
	for i in 3:
		tree.set_column_title(i, ["Move", "Animation", ""][i])
		tree.set_column_title_alignment(i, HORIZONTAL_ALIGNMENT_LEFT)
	var colors := { "Empty": &"disabled_font_color", "Own": &"success_color", "Borrowed": &"warning_color", "Missing": &"error_color" }
	var top := tree.create_item()
	for one: String in view.Armoury():
		var row := tree.create_item(top)
		var count := { "Empty": 0, "Own": 0, "Borrowed": 0, "Missing": 0 }
		for need: Dictionary in view.Needs(one):
			count[need.state] += 1
			var line := tree.create_item(row)
			line.set_text(0, need.name)
			line.set_text(1, need.clip if need.state != "Missing" else "missing")
			line.set_text(2, { "Empty": "empty, the game plays %s" % (need.from if need.from else "nothing"), "Own": "%d poses, the game plays it" % need.poses if need.poses else "", "Borrowed": "from " + need.from, "Missing": "plays %s instead" % need.from }[need.state])
			line.set_custom_color(1, EditorInterface.get_editor_theme().get_color(colors[need.state], &"Editor"))
			line.set_metadata(0, [need.clip, one])
		row.set_text(0, one)
		row.set_text(1, "%d empty, %d own, %d borrowed, %d missing" % [count.Empty, count.Own, count.Borrowed, count.Missing])
		row.collapsed = one != held
		row.set_selectable(0, false)
		row.set_selectable(1, false)
		row.set_selectable(2, false)
	tree.item_selected.connect(func() -> void:
		var what: Array = tree.get_selected().get_metadata(0)
		panel.hide()
		if what[0]:
			chosen = what[1]
			_play(what[0]))
	panel.add_child(tree)
	panel.popup_hide.connect(panel.queue_free)
	bar.add_child(panel)
	var scale := EditorInterface.get_editor_scale()
	panel.popup(Rect2i(Vector2i(needs.get_screen_position() + Vector2(0, needs.size.y)), Vector2i(Vector2(780, 620) * scale)))


# ---------- movements for somebody alone ----------

## Whatever lies in Animations/Hero/Own is in the list of movements, without anybody having to put it there.
func _adopt() -> void:
	var player := _player()
	var library := AnimationLibrary.new()
	if player.has_animation_library(&"Own"):
		library = player.get_animation_library(&"Own")
	for one: Dictionary in view.OwnOnes():
		var name: String = one.clip.get_file()
		if not library.has_animation(name):
			library.add_animation(name, load("res://Animations/Hero/%s.tres" % one.clip))
	if library.get_animation_list().size() > 0 and not player.has_animation_library(&"Own"):
		player.add_animation_library(&"Own", library)


## Into the bin of the computer, from where it can be fetched back.
func _throw_away(clip: String) -> void:
	var player := _player()
	var file := "res://Animations/Hero/%s.tres" % clip
	if OS.move_to_trash(ProjectSettings.globalize_path(file)) != OK:
		EditorInterface.get_editor_toaster().push_toast("%s could not be put into the bin" % clip, EditorToaster.SEVERITY_ERROR)
		return
	if player.assigned_animation == clip:
		_play("Idle_Loop")
	var library := player.get_animation_library(&"Own")
	library.remove_animation(clip.get_file())
	if library.get_animation_list_size() == 0:
		player.remove_animation_library(&"Own")
	EditorInterface.mark_scene_as_unsaved() # it may have been in there
	EditorInterface.get_resource_filesystem().update_file(file)
	EditorInterface.get_editor_toaster().push_toast("%s is in the bin" % clip)


func _show_owns() -> void:
	var player := _player()
	var open := String(player.assigned_animation) if player else ""
	var held: String = weapon.get_selected_metadata()
	var scale := EditorInterface.get_editor_scale()
	var panel := PopupPanel.new()
	panel.auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	var box := VBoxContainer.new()
	panel.add_child(box)
	# A new one.
	var title := Label.new()
	title.text = "Make one of %s for" % open
	box.add_child(title)
	var line := HBoxContainer.new()
	box.add_child(line)
	var says := Label.new()
	says.modulate.a = 0.7
	box.add_child(says)
	var make := Button.new()
	make.text = "Create"
	var lists: Array[OptionButton] = []
	var movements: PackedStringArray = view.Movements(open, held) if open and open != "RESET" else PackedStringArray()
	var mine: Dictionary = view.Whose(open)
	var picks := [["", movements, ""], ["Any class", view.Classes(), mine["class"]], ["Any weapon", view.Armoury(), mine["weapon"]], ["Any foe", view.Foes(), mine["foe"]]]
	for pick: Array in picks:
		var list := OptionButton.new()
		if pick[0]:
			list.add_item(pick[0])
			list.set_item_metadata(0, "")
		for one: String in pick[1]:
			list.add_item(one)
			list.set_item_metadata(list.item_count - 1, one)
			if one == pick[2]:
				list.select(list.item_count - 1)
		lists.append(list)
		line.add_child(list)
	lists[0].visible = movements.size() > 1
	line.add_child(make)
	var picked := func() -> Array:
		return lists.map(func(list: OptionButton) -> String: return list.get_selected_metadata() if list.item_count else "")
	var tell := func(_at := 0) -> void:
		var p: Array = picked.call()
		var named: String = view.NameFor(p[0], p[1], p[2], p[3])
		make.disabled = true
		if p[0] == "":
			says.text = "Open a movement first"
		elif p[1] + p[2] + p[3] == "":
			says.text = "Choose a class, a weapon, a foe, or more than one of them"
		elif FileAccess.file_exists("res://Animations/Hero/%s.tres" % named):
			says.text = "%s is there already, see below" % named
		else:
			make.disabled = false
			says.text = "%s, to begin with a copy of %s" % [named, view.From(p[0], p[1], p[2], p[3], held, open)]
	for list in lists:
		list.item_selected.connect(tell)
	tell.call()
	make.pressed.connect(func() -> void:
		var p: Array = picked.call()
		var made: String = view.MakeOwn(p[0], p[1], p[2], p[3], held, open)
		panel.hide()
		if made == "":
			EditorInterface.get_editor_toaster().push_toast("That could not be made, see the output", EditorToaster.SEVERITY_ERROR)
			return
		EditorInterface.get_resource_filesystem().update_file("res://Animations/Hero/%s.tres" % made)
		_adopt()
		_play(made))
	box.add_child(HSeparator.new())
	# Those there are.
	var tree := Tree.new()
	tree.size_flags_vertical = Control.SIZE_EXPAND_FILL
	tree.columns = 4
	tree.hide_root = true
	tree.column_titles_visible = true
	for i in 4:
		tree.set_column_title(i, ["Movement", "Class", "Weapon", "Foe"][i])
		tree.set_column_title_alignment(i, HORIZONTAL_ALIGNMENT_LEFT)
	var top := tree.create_item()
	for one: Dictionary in view.OwnOnes():
		var row := tree.create_item(top)
		row.set_metadata(0, one.clip)
		if one.known:
			for i in 4:
				var text: String = one[["movement", "class", "weapon", "foe"][i]]
				row.set_text(i, text if text else "any")
				if text == "":
					row.set_custom_color(i, Color(1, 1, 1, 0.4))
		else:
			row.set_text(0, one.clip.get_file())
			row.set_text(1, "is for nobody: unknown name")
			row.set_custom_color(1, EditorInterface.get_editor_theme().get_color(&"error_color", &"Editor"))
		row.add_button(3, EditorInterface.get_editor_theme().get_icon(&"Remove", &"EditorIcons"), 0, false, "Put this one into the bin: the game plays the next best again")
	if top.get_child_count() == 0:
		var row := tree.create_item(top)
		row.set_text(0, "None yet")
		row.set_selectable(0, false)
	tree.button_clicked.connect(func(row: TreeItem, _column: int, _id: int, _mouse: int) -> void:
		panel.hide()
		_throw_away(row.get_metadata(0)))
	tree.item_selected.connect(func() -> void:
		var what: String = tree.get_selected().get_metadata(0)
		panel.hide()
		_play(what))
	tree.select_mode = Tree.SELECT_ROW
	box.add_child(tree)
	panel.popup_hide.connect(panel.queue_free)
	bar.add_child(panel)
	panel.popup(Rect2i(Vector2i(owns.get_screen_position() + Vector2(0, owns.size.y)), Vector2i(Vector2(780, 460) * scale)))


## Opens another movement of the scene that is open.
func _play(clip: String) -> void:
	var player := _player()
	if player == null or not player.has_animation(clip):
		return
	player.assigned_animation = clip
	armed = " "
	EditorInterface.edit_node(player)
	await get_tree().process_frame
	player.seek(0.0, true)
	_show_joints()


## Handles sit on the bones that are seen. Those of a class are elsewhere than those of the hero.
func _wear() -> void:
	if not is_instance_valid(view):
		return
	view.Wear(doll.get_item_text(doll.selected))
	handles.forget()
	handles.seen = null
	if view.Differs:
		for child in view.get_children(true):
			if child is Skeleton3D and not child.is_queued_for_deletion():
				handles.seen = child
		handles.seen.pose_updated.connect(_doll_moved)
	_show_handles(handles.on)


## The doll is posed again in every picture, also while it stands still.
func _doll_moved() -> void:
	var doll_bones := handles.seen
	if not is_instance_valid(doll_bones) or not is_instance_valid(body):
		return
	var now: Array[Transform3D] = []
	for bone in doll_bones.get_bone_count():
		now.append(doll_bones.get_bone_pose(bone))
	if now != stands:
		stands = now
		body.update_gizmos()


# ---------- the skeleton ----------

## However such a scene was opened: its movements are in the animation panel and its joints can be turned at once.
func _scene_changed(root: Node) -> void:
	handles.forget()
	bar.visible = Handles.body_of(root) != null
	_follow(Handles.body_of(root))
	_look(root)
	if body == null:
		return
	for i in 3: # until the editor has chosen again what was chosen last time
		await get_tree().process_frame
	if root != EditorInterface.get_edited_scene_root():
		return
	EditorInterface.set_main_screen_editor("3D")
	EditorInterface.edit_node(root.get_node("Animations"))
	await get_tree().process_frame
	_place_poses()
	_show_joints()


## What there is to choose around the skeleton has nothing to work on. The skeleton is meant; the panel keeps the movement.
func _to_skeleton() -> void:
	var root := EditorInterface.get_edited_scene_root()
	var chosen := EditorInterface.get_selection().get_selected_nodes()
	if is_instance_valid(body) and chosen.size() == 1 and (chosen[0] == root.get_node("Animations") or chosen[0].is_ancestor_of(body)):
		_show_joints.call_deferred()


## Bones and joints are only drawn, and can only be turned, while the skeleton is chosen and the button for its joints is down.
## With the rig it is there instead of the points on the joints.
func _show_joints() -> void:
	if not is_instance_valid(body):
		return
	EditorInterface.edit_node(body)
	await get_tree().process_frame
	for menu: MenuButton in EditorInterface.get_base_control().find_children("*", "MenuButton", true, false):
		if menu.text == "Skeleton3D" and menu.is_visible_in_tree():
			joints = menu.get_parent().get_child(menu.get_index() + 1) as Button
	_hide_arrows()
	_put_joints()


## While that button is down the editor shows no arrows of its own at the feet of the skeleton.
func _hide_arrows() -> void:
	if is_instance_valid(joints) and joints.toggle_mode and not joints.button_pressed:
		joints.button_pressed = true
		_put_joints.call_deferred()


## Only the movement that is open changes, and only once the scene is saved does its file.
func _restore() -> void:
	var root := EditorInterface.get_edited_scene_root()
	var player := root.get_node_or_null("Animations") as AnimationPlayer if root else null
	if player == null or not player.has_animation(player.assigned_animation):
		return
	var now := player.get_animation(player.assigned_animation)
	var before: String = now.get_meta(&"replaces", "")
	var file := now.resource_path.replace("res://Animations/", "res://Animations/Originals/")
	if before and not FileAccess.file_exists(file): # one begun anew: the one before it is only looked at
		anew = player.assigned_animation
		_play(before)
		return
	if anew and player.assigned_animation.begins_with("Old/"):
		_play(anew)
		return
	if not FileAccess.file_exists(file):
		EditorInterface.get_editor_toaster().push_toast("%s was never thinned out, there is nothing to put back" % player.assigned_animation)
		return
	var undo := get_undo_redo()
	undo.create_action("Original of %s" % player.assigned_animation, UndoRedo.MERGE_DISABLE, now)
	undo.add_do_method(self, &"_put", now, ResourceLoader.load(file, "", ResourceLoader.CACHE_MODE_IGNORE))
	undo.add_do_method(now, &"emit_changed") # so the editor knows that this file has to be saved
	undo.add_undo_method(self, &"_put", now, now.duplicate(true))
	undo.add_undo_method(now, &"emit_changed")
	undo.commit_action()


## The movement stays the same thing, only what is in it changes.
func _put(into: Animation, from: Animation) -> void:
	PoseBar.copy_over(into, from)


## The orange box of the editor around what is selected. Around a whole body it is only in the way.
func _show_frame(yes: bool) -> void:
	for i in VIEWS:
		var camera := EditorInterface.get_editor_viewport_3d(i).get_camera_3d()
		var mask := camera.cull_mask | 1 << GIZMOS if yes else camera.cull_mask & ~(1 << GIZMOS)
		if mask != camera.cull_mask:
			camera.cull_mask = mask


## Nothing is deselected and nothing stops: the views only no longer draw it.
func _strip(on: bool) -> void:
	bare.icon = EditorInterface.get_editor_theme().get_icon(&"GuiVisibilityHidden" if on else &"GuiVisibilityVisible", &"EditorIcons")
	_put_joints()
	for i in VIEWS:
		var camera := EditorInterface.get_editor_viewport_3d(i).get_camera_3d()
		var own := 1 << GIZMOS | 1 << (GIZMOS + 1 + i)
		camera.cull_mask = camera.cull_mask & ~own if on else camera.cull_mask | own


## Whenever a skeleton is selected the editor makes the points on its joints anew.
func _hold_joints() -> void:
	if is_instance_valid(body):
		body.update_gizmos()
	if bare.button_pressed or is_instance_valid(body):
		_put_joints.call_deferred()


## The points on the joints lie among the things of the scene; from here on they lie where the bones do.
func _put_joints() -> void:
	var root := EditorInterface.get_edited_scene_root()
	if root == null:
		return
	for skeleton in root.find_children("*", "Skeleton3D", true, false):
		for child in skeleton.get_children(true):
			if child is MeshInstance3D and child.owner == null:
				child.layers = 0 if skeleton == body and (handles.on or is_instance_valid(view) and view.Differs) else 1 << GIZMOS


func _open(what: String) -> void:
	var kind := what.get_slice("/", 0)
	var clip := what.trim_prefix(kind + "/") # Side, or Cleaver/Side
	var files := EditorInterface.get_resource_filesystem()
	while files.is_scanning() or files.get_filesystem() == null:
		await get_tree().process_frame
	if Engine.has_meta(&"animation_desk"):
		return # it was only switched off and on again
	Engine.set_meta(&"animation_desk", true)
	await get_tree().create_timer(1.0).timeout # until the editor has opened what was open last time
	EditorInterface.open_scene_from_path("res://Scenes/Animation/%s.tscn" % kind)
	await get_tree().process_frame
	await get_tree().process_frame
	var root := EditorInterface.get_edited_scene_root()
	var player: AnimationPlayer = root.get_node("Animations") if root else null
	if player == null or not player.has_animation(clip):
		push_error("There is no movement %s" % what)
		return
	EditorInterface.set_main_screen_editor("3D")
	player.assigned_animation = clip
	EditorInterface.edit_node(player)
	await get_tree().process_frame
	player.seek(0.0, true)
	await _show_joints()
	print("Animation desk: ", what)
