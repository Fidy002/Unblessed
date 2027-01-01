@tool
extends Resource
## One pose of one body, by the names of its bones. Kept in Animations/Poses/<body>, see pose_library.gd. The game does not know it.

@export var turns: Dictionary[StringName, Quaternion] = {} # each bone as the one before it sees it
@export var places: Dictionary[StringName, Vector3] = {} # only bones that are not where they were modelled: mostly the hips
@export var picture := PackedByteArray() # WebP


## As the body stands now.
func read(body: Skeleton3D) -> void:
	for bone in body.get_bone_count():
		_note(body, bone, body.get_bone_pose_rotation(bone).normalized(), body.get_bone_pose_position(bone))


## As a movement has it at that moment. there: the path from the root of the scene to the body.
func read_from(movement: Animation, time: float, body: Skeleton3D, there: NodePath) -> void:
	for bone in body.get_bone_count():
		var path := NodePath("%s:%s" % [there, body.get_bone_name(bone)])
		var rest := body.get_bone_rest(bone)
		var turn := movement.find_track(path, Animation.TYPE_ROTATION_3D)
		var place := movement.find_track(path, Animation.TYPE_POSITION_3D)
		_note(body, bone,
			movement.rotation_track_interpolate(turn, time) if turn >= 0 and movement.track_get_key_count(turn) else rest.basis.get_rotation_quaternion(),
			movement.position_track_interpolate(place, time) if place >= 0 and movement.track_get_key_count(place) else rest.origin)


func _note(body: Skeleton3D, bone: int, turn: Quaternion, place: Vector3) -> void:
	var name := StringName(body.get_bone_name(bone))
	turns[name] = turn
	if place.distance_to(body.get_bone_rest(bone).origin) > 0.0005:
		places[name] = place


func put(body: Skeleton3D) -> void:
	for bone in body.get_bone_count():
		var name := StringName(body.get_bone_name(bone))
		if turns.has(name):
			body.set_bone_pose_rotation(bone, turns[name])
			body.set_bone_pose_position(bone, places.get(name, body.get_bone_rest(bone).origin))
