@tool
extends EditorPlugin
## Opens one movement of one body, ready to be changed: godot --editor -- --animation=Hero/Walk
## In GDScript, so that it also works where the game has not been built yet.

const WORD := "--animation="


func _enter_tree() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with(WORD):
			_open.call_deferred(arg.trim_prefix(WORD))


func _open(what: String) -> void:
	var kind := what.get_slice("/", 0)
	var clip := what.get_slice("/", 1)
	var files := EditorInterface.get_resource_filesystem()
	while files.is_scanning() or files.get_filesystem() == null:
		await get_tree().process_frame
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
	for menu: MenuButton in EditorInterface.get_editor_main_screen().find_children("*", "MenuButton", true, false):
		if menu.text == "Skeleton3D" and menu.is_visible_in_tree():
			var joints := menu.get_parent().get_child(menu.get_index() + 1) as Button
			if joints and joints.toggle_mode:
				joints.button_pressed = true
	print("Animation desk: ", what)
