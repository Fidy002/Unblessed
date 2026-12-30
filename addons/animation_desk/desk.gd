@tool
extends EditorPlugin
## Opens one movement of one body, ready to be changed: godot --editor -- --animation=Hero/Walk, or Movesets/Cleaver/Side
## In GDScript, so that it also works where the game has not been built yet.

const WORD := "--animation="
# Where the 3D editor draws what is not part of the scene: bones and frames, and from there on the rings of each of its views.
const GIZMOS := 26
const VIEWS := 4

var bare: Button
var back: Button


func _enter_tree() -> void:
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
	add_control_to_container(CONTAINER_SPATIAL_EDITOR_MENU, bare)
	back = Button.new()
	back.theme_type_variation = &"FlatButton"
	back.icon = EditorInterface.get_editor_theme().get_icon(&"UndoRedo", &"EditorIcons")
	back.text = "Original"
	back.tooltip_text = "Put this one movement back to how it was before its poses were thinned out. Ctrl+Z takes that back"
	back.pressed.connect(_restore)
	add_control_to_container(CONTAINER_SPATIAL_EDITOR_MENU, back)
	EditorInterface.get_selection().selection_changed.connect(_hold_joints)

	for arg in OS.get_cmdline_user_args():
		if arg.begins_with(WORD):
			_open.call_deferred(arg.trim_prefix(WORD))


func _exit_tree() -> void:
	if bare == null:
		return # this file was replaced while an older one was running
	EditorInterface.get_selection().selection_changed.disconnect(_hold_joints)
	_strip(false)
	remove_control_from_container(CONTAINER_SPATIAL_EDITOR_MENU, bare)
	bare.queue_free()
	remove_control_from_container(CONTAINER_SPATIAL_EDITOR_MENU, back)
	back.queue_free()


## Only the movement that is open changes, and only once the scene is saved does its file.
func _restore() -> void:
	var root := EditorInterface.get_edited_scene_root()
	var player := root.get_node_or_null("Animations") as AnimationPlayer if root else null
	if player == null or not player.has_animation(player.assigned_animation):
		return
	var now := player.get_animation(player.assigned_animation)
	var file := now.resource_path.replace("res://Animations/", "res://Animations/Originals/")
	if not FileAccess.file_exists(file):
		EditorInterface.get_editor_toaster().push_toast("%s was never thinned out, there is nothing to put back" % player.assigned_animation)
		return
	var undo := get_undo_redo()
	undo.create_action("Original of %s" % player.assigned_animation, UndoRedo.MERGE_DISABLE, now)
	undo.add_do_method(self, &"_put", now, ResourceLoader.load(file, "", ResourceLoader.CACHE_MODE_IGNORE))
	undo.add_undo_method(self, &"_put", now, now.duplicate(true))
	undo.commit_action()


## The movement stays the same thing, only what is in it changes.
func _put(into: Animation, from: Animation) -> void:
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
	if bare.button_pressed:
		_put_joints.call_deferred()


## The points on the joints lie among the things of the scene; from here on they lie where the bones do.
func _put_joints() -> void:
	var root := EditorInterface.get_edited_scene_root()
	if root == null:
		return
	for skeleton in root.find_children("*", "Skeleton3D", true, false):
		for child in skeleton.get_children(true):
			if child is MeshInstance3D and child.owner == null:
				child.layers = 1 << GIZMOS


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
	# The animation panel keeps the movement; with the skeleton selected its joints can be turned at once.
	EditorInterface.edit_node(root.get_node("Model").find_children("*", "Skeleton3D", true, false)[0])
	await get_tree().process_frame
	for menu: MenuButton in EditorInterface.get_base_control().find_children("*", "MenuButton", true, false):
		if menu.text == "Skeleton3D" and menu.is_visible_in_tree():
			var joints := menu.get_parent().get_child(menu.get_index() + 1) as Button
			if joints and joints.toggle_mode:
				joints.button_pressed = true
	print("Animation desk: ", what)
