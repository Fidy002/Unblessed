@tool
extends PopupPanel
## Poses to begin with: those that were kept, and those of every movement this body has. A click puts one into the movement that is open.
## Each is a file of its own in Animations/Poses/<body>.

signal wanted(pose: Resource, name: String)

const Saved := preload("saved_pose.gd")
const Stage := preload("pose_stage.gd")
const HOME := "res://Animations/Poses/%s"
const MOST := 30 # poses of one movement that are shown

var body: Skeleton3D
var player: AnimationPlayer
var view: Node3D
var weapon := ""
var folder := ""

var name_field := LineEdit.new()
var save := Button.new()
var from := OptionButton.new()
var search := LineEdit.new()
var list := ItemList.new()
var says := Label.new()
var menu := PopupMenu.new()
var stage: Stage
var poses := [] # what the list shows
var turn := 0 # counts up with each list: pictures for an older one are no longer wanted


func _init(of: Skeleton3D = null, plays: AnimationPlayer = null, doll: Node3D = null, held := "", open := "", at := 0.0) -> void:
	body = of
	player = plays
	view = doll
	weapon = held
	if of == null:
		return
	auto_translate_mode = Node.AUTO_TRANSLATE_MODE_DISABLED
	folder = HOME % EditorInterface.get_edited_scene_root().scene_file_path.get_file().get_basename()
	var scale := EditorInterface.get_editor_scale()
	var box := VBoxContainer.new()
	add_child(box)
	var line := HBoxContainer.new()
	box.add_child(line)
	name_field.placeholder_text = "Name for the pose he is in now"
	name_field.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	name_field.text_changed.connect(_say_save.unbind(1))
	name_field.text_submitted.connect(func(_text: String) -> void: if not save.disabled: _save_now())
	line.add_child(name_field)
	save.pressed.connect(_save_now)
	line.add_child(save)
	line = HBoxContainer.new()
	box.add_child(line)
	from.tooltip_text = "The poses that were kept, or those of a movement"
	from.add_item("Library")
	from.set_item_metadata(0, "")
	for one in player.get_animation_list():
		if one != "RESET":
			from.add_item(one)
			from.set_item_metadata(from.item_count - 1, one)
	from.item_selected.connect(func(_i: int) -> void: fill())
	from.fit_to_longest_item = false
	from.custom_minimum_size.x = 260 * scale
	line.add_child(from)
	search.placeholder_text = "Search"
	search.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	search.text_changed.connect(_search)
	line.add_child(search)
	list.size_flags_vertical = Control.SIZE_EXPAND_FILL
	list.icon_mode = ItemList.ICON_MODE_TOP
	list.max_columns = 0
	list.same_column_width = true
	list.fixed_column_width = int((Stage.SIDE + 8) * scale)
	list.fixed_icon_size = Vector2i(Vector2.ONE * Stage.SIDE * scale)
	list.item_clicked.connect(_clicked)
	box.add_child(list)
	says.modulate.a = 0.7
	says.text = "Click: put it into %s at %.2f s, with a key for every bone. Right click: keep it or throw it away" % [open, at] if open else "Open a movement to put a pose into it"
	box.add_child(says)
	menu.id_pressed.connect(_chose)
	add_child(menu)
	stage = Stage.new()
	add_child(stage)
	_say_save()


func _ready() -> void:
	if body == null:
		return
	stage.dress(body, player, EditorInterface.get_edited_scene_root().get_node("Model"), view, weapon)
	fill()


# ---------- what is shown ----------

func fill() -> void:
	turn += 1
	poses.clear()
	var movement: String = from.get_selected_metadata()
	if movement == "":
		for file in DirAccess.get_files_at(folder) if DirAccess.dir_exists_absolute(folder) else PackedStringArray():
			if file.ends_with(".tres"):
				var pose: Resource = ResourceLoader.load(folder + "/" + file)
				if pose is Saved:
					poses.append({ name = file.get_basename(), pose = pose, file = folder + "/" + file })
	else:
		var clip := player.get_animation(movement)
		var there := EditorInterface.get_edited_scene_root().get_path_to(body)
		for time in times_of(clip):
			var pose := Saved.new()
			pose.read_from(clip, time, body, there)
			poses.append({ name = "%.2f s" % time, pose = pose, file = "" })
	_search(search.text)


## The moments at which a movement has keys. Of one with keys everywhere some, evenly.
static func times_of(clip: Animation) -> PackedFloat64Array:
	var all := PackedFloat64Array()
	for track in clip.get_track_count():
		if clip.track_get_type(track) in [Animation.TYPE_ROTATION_3D, Animation.TYPE_POSITION_3D]:
			for key in clip.track_get_key_count(track):
				all.append(clip.track_get_key_time(track, key))
	all.sort()
	var made := PackedFloat64Array()
	for time in all:
		if made.is_empty() or time - made[-1] > 0.02:
			made.append(time)
	if made.size() <= MOST:
		return made
	var some := PackedFloat64Array()
	for i in MOST:
		some.append(made[roundi(float(i) * (made.size() - 1) / (MOST - 1))])
	return some


## In the library by name; otherwise it looks for a movement.
func _search(text: String) -> void:
	list.clear()
	var library: bool = from.get_selected_metadata() == ""
	for i in poses.size():
		if library and text and not poses[i].name.containsn(text):
			continue
		var at := list.add_item(poses[i].name)
		list.set_item_metadata(at, i)
		list.set_item_tooltip(at, poses[i].name)
	if library and text:
		for i in range(1, from.item_count):
			var movement: String = from.get_item_metadata(i)
			if movement.containsn(text):
				var at := list.add_item(movement, EditorInterface.get_editor_theme().get_icon(&"Animation", &"EditorIcons"))
				list.set_item_metadata(at, movement)
				list.set_item_tooltip(at, "Show the poses of this movement")
	elif library and poses.is_empty():
		var at := list.add_item("Nothing kept yet", null, false)
		list.set_item_metadata(at, -1)
	turn += 1
	_draw_pictures(turn)


func _draw_pictures(mine: int) -> void:
	for at in list.item_count:
		if mine != turn or at >= list.item_count:
			return
		var which: Variant = list.get_item_metadata(at)
		if not which is int or which < 0:
			continue
		var one: Dictionary = poses[which]
		if not one.has("picture"):
			var picture := Image.new()
			if one.pose.picture.is_empty() or picture.load_webp_from_buffer(one.pose.picture) != OK:
				picture = await stage.take(one.pose)
			if picture == null: # without a screen
				continue
			one.picture = ImageTexture.create_from_image(picture)
			if mine != turn:
				return
		list.set_item_icon(at, one.picture)


# ---------- what is done with them ----------

func _clicked(at: int, _place: Vector2, button: int) -> void:
	var which: Variant = list.get_item_metadata(at)
	if which is String:
		for i in from.item_count:
			if from.get_item_metadata(i) == which:
				from.select(i)
		search.text = ""
		fill()
		return
	if which < 0:
		return
	if button == MOUSE_BUTTON_LEFT:
		var one: Dictionary = poses[which]
		hide()
		wanted.emit(one.pose, one.name)
	elif button == MOUSE_BUTTON_RIGHT:
		menu.clear()
		menu.set_meta(&"which", which)
		if poses[which].file:
			menu.add_item("Put it into the bin", 1)
		else:
			menu.add_item("Keep it in the library", 0)
		menu.position = Vector2i(get_mouse_position()) + position
		menu.popup()


func _chose(what: int) -> void:
	var one: Dictionary = poses[menu.get_meta(&"which")]
	if what == 1:
		if OS.move_to_trash(ProjectSettings.globalize_path(one.file)) != OK:
			EditorInterface.get_editor_toaster().push_toast("%s could not be put into the bin" % one.name, EditorToaster.SEVERITY_ERROR)
			return
		EditorInterface.get_resource_filesystem().update_file(one.file)
		fill()
		return
	var name := name_field.text.strip_edges()
	if name == "":
		name = "%s %s" % [String(from.get_selected_metadata()).replace("/", " "), one.name]
	while FileAccess.file_exists(_file(name)):
		name += " more"
	_keep(one.pose, name)


func _file(name: String) -> String:
	return "%s/%s.tres" % [folder, name.strip_edges().validate_filename()]


func _say_save() -> void:
	var name := name_field.text.strip_edges()
	save.disabled = name == ""
	save.text = "Replace this pose" if name and FileAccess.file_exists(_file(name)) else "Keep this pose"


func _save_now() -> void:
	var pose := Saved.new()
	pose.read(body)
	save.disabled = true
	await _keep(pose, name_field.text.strip_edges())


func _keep(pose: Resource, name: String) -> void:
	turn += 1 # the stage is needed for this one now
	var file := _file(name)
	DirAccess.make_dir_recursive_absolute(folder)
	var error := ResourceSaver.save(pose, file) # at once, in case the window is closed before there is a picture
	if error != OK:
		EditorInterface.get_editor_toaster().push_toast("%s could not be saved: %s" % [name, error_string(error)], EditorToaster.SEVERITY_ERROR)
		_say_save()
		return
	var picture: Image = await stage.take(pose)
	if picture:
		pose.picture = picture.save_webp_to_buffer(true, 0.8)
		ResourceSaver.save(pose, file)
	pose.take_over_path(file)
	EditorInterface.get_resource_filesystem().update_file(file)
	name_field.clear()
	_say_save()
	from.select(0)
	search.clear()
	fill()
