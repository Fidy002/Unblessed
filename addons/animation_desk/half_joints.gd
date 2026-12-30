@tool
extends SkeletonModifier3D
## The bones that only round off the joints of a stray turn half as far as the joint is bent, as they do in the game.
## They are not part of any movement and nobody has to turn them.

# The bone, the one above its joint, the one below it.
const PARTS := [["root", "", "upper"], ["bend1", "upper", "lower"], ["bend2", "lower", "end"]]


func _process_modification_with_delta(_delta: float) -> void:
	var body := get_skeleton()
	for limb: String in ["armR_", "armL_", "beinR_", "beinL_"]:
		for part: Array in PARTS:
			var it := body.find_bone(limb + part[0])
			var above := body.find_bone(limb + part[1] if part[1] else "chest" if limb.begins_with("arm") else "pelvis")
			var below := body.find_bone(limb + part[2])
			if it < 0 or above < 0 or below < 0:
				continue
			var from_above := _turned(body, above) * _made(body, above).inverse() * _made(body, it)
			var from_below := _turned(body, below) * _made(body, below).inverse() * _made(body, it)
			body.set_bone_global_pose(it, Transform3D(Basis(from_above.normalized().slerp(from_below.normalized(), 0.5)), body.get_bone_global_pose(below).origin))


func _turned(body: Skeleton3D, bone: int) -> Quaternion:
	return body.get_bone_global_pose(bone).basis.get_rotation_quaternion()


func _made(body: Skeleton3D, bone: int) -> Quaternion:
	return body.get_bone_global_rest(bone).basis.get_rotation_quaternion()
