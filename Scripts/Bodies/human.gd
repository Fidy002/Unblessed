@tool
extends Resource
## How far the joints of a man go, and how they get from one pose to the next. The values are in Data/Human.tres, in degrees.
##   The rig of the animation desk stops at them (handles.gd). A joint that is already further in a pose stays there, it only goes no further.
##   Between two poses the game and the desk ask "played": the engine turns every bone on the shortest way, which may lead through the
##   back or around the arm's own axis. Where it does, that limb takes the way a man would. The poses themselves stay exactly as they are.
## Godot's own limits (JointLimitationCone3D) know only a cone and no twist, and its two-bone IK takes none. So only the cone is the same here.
## In GDScript, so that the desk has it before the game is built. The game calls it from ClipLibrary.
##
## All values are for a left limb and seen from the pose with arms spread: X to the left, Y up, Z ahead. The right one is its mirror image.

@export_group("Shoulder")
## The middle of all directions the upper arm can point in, and how far it gets from there.
@export var shoulder_middle := Vector3(0.75, -0.1, 0.65)
@export_range(0, 180) var shoulder_cone := 108.0
## Around its own axis: outward, inward.
@export var shoulder_twist := Vector2(-110, 90)
@export_group("Elbow")
@export_range(0, 170) var elbow_bend := 150.0
@export_group("Wrist")
## Forearm and hand around their axis, away from the thumb pointing up.
@export var wrist_twist := Vector2(-120, 70)
@export var wrist_bend := Vector2(-80, 80)
@export var wrist_side := Vector2(-40, 40)
@export_group("Hip")
@export var hip_middle := Vector3(0.25, -0.7, 0.65)
@export_range(0, 180) var hip_cone := 80.0
@export var hip_twist := Vector2(-65, 45)
@export_group("Knee")
@export_range(0, 170) var knee_bend := 150.0
@export_group("Ankle")
@export var ankle_twist := Vector2(-40, 40)
## Toes up, toes down.
@export var ankle_bend := Vector2(-40, 60)
@export var ankle_side := Vector2(-30, 30)
@export_group("Trunk")
## For each bone: bent back and ahead, to one side, around itself.
@export var trunk := {
	"spine_01": PackedFloat32Array([-20, 30, 20, 25]),
	"spine_02": PackedFloat32Array([-20, 45, 20, 25]),
	"spine_03": PackedFloat32Array([-20, 40, 25, 45]),
	"neck_01": PackedFloat32Array([-40, 30, 25, 40]),
	"Head": PackedFloat32Array([-40, 40, 25, 60]),
	"clavicle_l": PackedFloat32Array([-15, 35, 30, 15]),
	"clavicle_r": PackedFloat32Array([-15, 35, 30, 15]),
}
@export_group("Between two poses")
## So far outside all this the way between two poses may lead before the limb takes another.
@export_range(0, 45) var patience := 8.0
## So much further than needed a joint may turn on that way.
@export_range(0, 180) var detour := 60.0

const FREE := &"free_joints" # a movement that says so is left alone
const HELD := &"held" # in the copy that is played: the bones that go another way
const LIMBS := [["upperarm", "lowerarm", "hand"], ["thigh", "calf", "foot"]]
# What describes a limb, whatever its bones share out among themselves:
#   where the upper part points (two), around itself, how far elbow or knee are bent, two that only say which bone does it, hand or foot (three)
enum { WAY_A, WAY_B, TWIST, BEND, SLACK, ROLL, END_BEND, END_SIDE, END_TWIST }
const STRAIGHT := 4.0 # degrees: which way a straighter limb is bent nobody can say

var known := {} # skeleton: its limbs


# ---------- turns ----------

static func turn(axis: Vector3, degrees: float) -> Quaternion:
	return Quaternion(axis, deg_to_rad(degrees))


static func arc(from: Vector3, to: Vector3) -> Quaternion:
	if from.dot(to) < -0.99999:
		return Quaternion(from.cross(Vector3.UP if absf(from.y) < 0.9 else Vector3.RIGHT).normalized(), PI)
	return Quaternion(from, to)


## Degrees around an axis, and what is left without that.
static func twist_of(q: Quaternion, axis: Vector3) -> float:
	return rad_to_deg(wrapf(2.0 * atan2(Vector3(q.x, q.y, q.z).dot(axis), q.w), -PI, PI))


static func swing_of(q: Quaternion, axis: Vector3) -> Vector3:
	var s := (q * turn(axis, -twist_of(q, axis))).normalized()
	if s.w < 0.0:
		s = -s
	var v := Vector3(s.x, s.y, s.z)
	var l := v.length()
	return v / l * rad_to_deg(2.0 * atan2(l, s.w)) if l > 1e-6 else Vector3.ZERO


static func swing(v: Vector3) -> Quaternion:
	var l := v.length()
	return Quaternion(v / l, deg_to_rad(l)) if l > 1e-4 else Quaternion.IDENTITY


static func mirrored(q: Quaternion) -> Quaternion:
	return Quaternion(q.x, -q.y, -q.z, q.w)


# ---------- the bones ----------

## A limb of this skeleton by its last bone. Empty: that is none a man has.
func limb_of(body: Skeleton3D, end: int) -> Dictionary:
	return parts(body).limbs.get(end, {})


func parts(body: Skeleton3D) -> Dictionary:
	if known.has(body.get_instance_id()):
		return known[body.get_instance_id()]
	var all := { limbs = {}, trunk = {} }
	for side: String in ["_l", "_r"]:
		for names: Array in LIMBS:
			var bones := names.map(func(n: String) -> int: return body.find_bone(n + side))
			if bones.has(-1):
				continue
			var arm: bool = names[0] == "upperarm"
			var limb := { bones = bones, right = side == "_r", arm = arm, above = [], rest = [] }
			for bone: int in bones:
				limb.above.append(body.get_bone_global_rest(body.get_bone_parent(bone)).basis.get_rotation_quaternion())
				limb.rest.append(body.get_bone_rest(bone).basis.get_rotation_quaternion())
			var at := bones.map(func(b: int) -> Vector3: return body.get_bone_global_rest(b).origin * (Vector3(-1, 1, 1) if limb.right else Vector3.ONE))
			limb.along = (at[1] - at[0]).normalized()
			limb.below = (at[2] - at[1]).normalized()
			limb.hinge = (Vector3.DOWN if arm else Vector3.RIGHT).slide(limb.below).normalized()
			limb.a = (Vector3.BACK if arm else Vector3.RIGHT).slide(limb.along).normalized()
			limb.b = limb.along.cross(limb.a)
			limb.c = (Vector3.BACK if arm else Vector3.RIGHT).slide(limb.below).normalized()
			limb.d = limb.below.cross(limb.c)
			limb.middle = (shoulder_middle if arm else hip_middle).normalized()
			all.limbs[bones[2]] = limb
	for name: String in trunk:
		var bone := body.find_bone(name)
		if bone < 0:
			continue
		var beam := name.begins_with("clavicle")
		var along := Vector3.RIGHT if beam else Vector3.UP
		all.trunk[bone] = { right = name.ends_with("_r"), along = along, a = Vector3.BACK if beam else Vector3.RIGHT, b = Vector3.UP if beam else Vector3.BACK, name = name,
			above = body.get_bone_global_rest(body.get_bone_parent(bone)).basis.get_rotation_quaternion(), rest = body.get_bone_rest(bone).basis.get_rotation_quaternion() }
	known[body.get_instance_id()] = all
	return all


## From what the bone itself says to how far it is turned from the spread arms, in the axes of the room, and back.
static func _out(q: Quaternion, above: Quaternion, rest: Quaternion, right: bool) -> Quaternion:
	var m := (above * q * rest.inverse() * above.inverse()).normalized()
	return mirrored(m) if right else m


static func _in(m: Quaternion, above: Quaternion, rest: Quaternion, right: bool) -> Quaternion:
	return (above.inverse() * (mirrored(m) if right else m) * above * rest).normalized()


## turns: of the three bones, as each says itself. near: the same limb a moment before, so nothing jumps by a full turn.
func state(limb: Dictionary, turns: Array, near := PackedFloat32Array()) -> PackedFloat32Array:
	var m := range(3).map(func(i: int) -> Quaternion: return _out(turns[i], limb.above[i], limb.rest[i], limb.right))
	var all := PackedFloat32Array()
	all.resize(9)
	var way := swing_of(m[0], limb.along)
	all[WAY_A] = way.dot(limb.a)
	all[WAY_B] = way.dot(limb.b)
	var points: Vector3 = m[1] * limb.below
	all[BEND] = rad_to_deg(limb.below.angle_to(points))
	var slack := near[SLACK] if near else 0.0
	if all[BEND] > STRAIGHT:
		slack = rad_to_deg(limb.hinge.signed_angle_to(limb.below.cross(points).normalized(), limb.below))
		if near:
			slack = near[SLACK] + wrapf(slack - near[SLACK], -180, 180)
	all[SLACK] = slack
	var about: Vector2 = shoulder_twist if limb.arm else hip_twist
	var middle := (about.x + about.y) * 0.5
	all[TWIST] = middle + wrapf(twist_of(m[0], limb.along) + slack - middle, -180, 180)
	# The forearm without the bend of the elbow.
	var roll := twist_of((turn(limb.below, slack) * turn(limb.hinge, all[BEND])).inverse() * m[1], limb.below)
	all[ROLL] = near[ROLL] + wrapf(roll - near[ROLL], -180, 180) if near else roll
	var end: Quaternion = (turn(limb.below, roll) * m[2]).normalized()
	var off := swing_of(end, limb.below)
	all[END_BEND] = off.dot(limb.c)
	all[END_SIDE] = off.dot(limb.d)
	all[END_TWIST] = twist_of(end, limb.below)
	return all


## The same, but what goes around an axis goes on from where it was last, also past half a turn.
func follow(all: PackedFloat32Array, last: PackedFloat32Array) -> PackedFloat32Array:
	for what in [TWIST, END_TWIST]:
		all[what] = last[what] + wrapf(all[what] - last[what], -180, 180)
	return all


## The turns of the three bones again.
func turns_of(limb: Dictionary, all: PackedFloat32Array) -> Array:
	var m := [
		swing(limb.a * all[WAY_A] + limb.b * all[WAY_B]) * turn(limb.along, all[TWIST] - all[SLACK]),
		turn(limb.below, all[SLACK]) * turn(limb.hinge, all[BEND]) * turn(limb.below, all[ROLL]),
		turn(limb.below, -all[ROLL]) * swing(limb.c * all[END_BEND] + limb.d * all[END_SIDE]) * turn(limb.below, all[END_TWIST]),
	]
	return range(3).map(func(i: int) -> Quaternion: return _in(m[i], limb.above[i], limb.rest[i], limb.right))


# ---------- the limits ----------

func _range(limb: Dictionary, what: int) -> Vector2:
	match what:
		TWIST: return shoulder_twist if limb.arm else hip_twist
		BEND: return Vector2(0, elbow_bend if limb.arm else knee_bend)
		END_BEND: return wrist_bend if limb.arm else ankle_bend
		END_SIDE: return wrist_side if limb.arm else ankle_side
	return wrist_twist if limb.arm else ankle_twist


func _off_middle(limb: Dictionary, all: PackedFloat32Array) -> float:
	return rad_to_deg((swing(limb.a * all[WAY_A] + limb.b * all[WAY_B]) * limb.along).angle_to(limb.middle))


## The same limb within its limits. also: poses that are allowed whatever they are.
func within(limb: Dictionary, all: PackedFloat32Array, also: Array) -> PackedFloat32Array:
	var made := all.duplicate()
	for what in [TWIST, BEND, END_BEND, END_SIDE, END_TWIST]:
		if what == TWIST and all[BEND] < STRAIGHT:
			continue
		var least := _range(limb, what)
		for pose: PackedFloat32Array in also:
			if what != TWIST or pose[BEND] >= STRAIGHT:
				least = Vector2(minf(least.x, pose[what]), maxf(least.y, pose[what]))
		made[what] = clampf(all[what], least.x, least.y)
	var cone: float = shoulder_cone if limb.arm else hip_cone
	for pose: PackedFloat32Array in also:
		cone = maxf(cone, _off_middle(limb, pose))
	var points: Vector3 = swing(limb.a * all[WAY_A] + limb.b * all[WAY_B]) * limb.along
	var off := rad_to_deg(points.angle_to(limb.middle))
	if off > cone:
		points = Quaternion(limb.middle.cross(points).normalized(), deg_to_rad(cone)) * limb.middle
		var way := swing_of(arc(limb.along, points), limb.along)
		made[WAY_A] = way.dot(limb.a)
		made[WAY_B] = way.dot(limb.b)
	return made


## How far outside it is, in degrees, the largest first. A limb that is almost straight can hardly be twisted.
func outside(limb: Dictionary, all: PackedFloat32Array, also: Array) -> PackedFloat32Array:
	var good := within(limb, all, also)
	return PackedFloat32Array([Vector2(all[WAY_A] - good[WAY_A], all[WAY_B] - good[WAY_B]).length(), (all[TWIST] - good[TWIST]) * smoothstep(STRAIGHT, 25.0, all[BEND]),
		all[END_BEND] - good[END_BEND], all[END_SIDE] - good[END_SIDE], all[END_TWIST] - good[END_TWIST]])


## The same for one bone of the trunk: bent, to the side, around itself.
func state_of(bone: Dictionary, q: Quaternion) -> Vector3:
	var m := _out(q, bone.above, bone.rest, bone.right)
	var off := swing_of(m, bone.along)
	return Vector3(off.dot(bone.a), off.dot(bone.b), twist_of(m, bone.along))


func turn_of(bone: Dictionary, all: Vector3) -> Quaternion:
	return _in(swing(bone.a * all.x + bone.b * all.y) * turn(bone.along, all.z), bone.above, bone.rest, bone.right)


func within_one(bone: Dictionary, all: Vector3, also: Array) -> Vector3:
	var far: PackedFloat32Array = trunk[bone.name]
	var low := Vector3(far[0], -far[2], -far[3])
	var high := Vector3(far[1], far[2], far[3])
	for pose: Vector3 in also:
		low = low.min(pose)
		high = high.max(pose)
	return all.clamp(low, high)


# ---------- from one pose to the next ----------

## The movement as it is played: the very same one, or a copy in which some limbs go another way between their poses.
## Only for those made pose by pose. In one that was recorded there is nothing between the poses that anybody has to find.
func played(movement: Animation, body: Skeleton3D) -> Animation:
	if movement == null or movement.has_meta(FREE) or movement.loop_mode != Animation.LOOP_NONE or not (movement.has_meta(&"replaces") or movement.has_meta(&"whole_poses")):
		return movement
	var tracks := {}
	for track in movement.get_track_count():
		if movement.track_get_type(track) == Animation.TYPE_ROTATION_3D and movement.track_get_key_count(track) > 0 and movement.track_is_enabled(track):
			tracks[body.find_bone(movement.track_get_path(track).get_concatenated_subnames())] = track
	var made := {} # bone: its keys
	var all := parts(body)
	for limb: Dictionary in all.limbs.values():
		_find_way(movement, tracks, limb.bones, limb.rest, made,
			func(turns: Array, near: PackedFloat32Array) -> PackedFloat32Array: return state(limb, turns, near),
			func(now: PackedFloat32Array) -> Array: return turns_of(limb, now),
			func(now: PackedFloat32Array, a: PackedFloat32Array, b: PackedFloat32Array) -> float:
				var most := 0.0
				for off in outside(limb, now, [a, b]):
					most = maxf(most, absf(off))
				return most,
			[TWIST, END_TWIST])
	for bone: int in all.trunk:
		var it: Dictionary = all.trunk[bone]
		_find_way(movement, tracks, [bone], [it.rest], made,
			func(turns: Array, _near: PackedFloat32Array) -> PackedFloat32Array:
				var now := state_of(it, turns[0])
				return PackedFloat32Array([now.x, now.y, now.z]),
			func(now: PackedFloat32Array) -> Array: return [turn_of(it, Vector3(now[0], now[1], now[2]))],
			func(now: PackedFloat32Array, a: PackedFloat32Array, b: PackedFloat32Array) -> float:
				var is_at := Vector3(now[0], now[1], now[2])
				return (is_at - within_one(it, is_at, [Vector3(a[0], a[1], a[2]), Vector3(b[0], b[1], b[2])])).length(),
			[2])
	if made.is_empty():
		return movement
	var copy: Animation = movement.duplicate(true)
	var held := PackedInt32Array()
	for bone: int in made:
		if not tracks.has(bone):
			continue # it stands as it was made, all along
		var track: int = tracks[bone]
		for key in range(copy.track_get_key_count(track) - 1, -1, -1):
			copy.track_remove_key(track, key)
		copy.track_set_interpolation_type(track, Animation.INTERPOLATION_LINEAR)
		for key: Array in made[bone]:
			copy.rotation_track_insert_key(track, key[0], key[1])
		held.append(bone)
	copy.set_meta(HELD, held)
	return copy


## read: from turns of bones to numbers. write: back. off: degrees outside of what two poses and the limits allow. around: which numbers go around an axis.
func _find_way(movement: Animation, tracks: Dictionary, bones: Array, rest: Array, made: Dictionary, read: Callable, write: Callable, off: Callable, around: Array) -> void:
	var times := PackedFloat64Array()
	for bone: int in bones:
		if tracks.has(bone):
			for key in movement.track_get_key_count(tracks[bone]):
				var time := movement.track_get_key_time(tracks[bone], key)
				if not times.has(time):
					times.append(time)
	times.sort()
	if times.size() < 2:
		return
	var at := func(time: float) -> Array:
		return range(bones.size()).map(func(i: int) -> Quaternion:
			return movement.rotation_track_interpolate(tracks[bones[i]], time).normalized() if tracks.has(bones[i]) else rest[i])
	var poses: Array[PackedFloat32Array] = []
	var turns := []
	for time in times:
		turns.append(at.call(time))
		poses.append(read.call(turns[-1], poses[-1] if poses else PackedFloat32Array()))
	# Does the engine's way stay with what a man can do?
	var astray := false
	for i in times.size() - 1:
		var last := poses[i]
		var way := PackedFloat32Array()
		way.resize(around.size())
		var looks := clampi(ceili((times[i + 1] - times[i]) * 60.0), 4, 24)
		for look in range(1, looks + 1):
			var now: PackedFloat32Array = read.call(at.call(lerpf(times[i], times[i + 1], float(look) / looks)), last)
			if off.call(now, poses[i], poses[i + 1]) > patience:
				astray = true
			for j in around.size():
				if bones.size() == 1 or now[BEND] > 25.0 or around[j] != TWIST:
					way[j] += absf(wrapf(now[around[j]] - last[around[j]], -180, 180))
			last = now
		for j in around.size():
			if way[j] > absf(poses[i + 1][around[j]] - poses[i][around[j]]) + detour:
				astray = true
		if astray:
			break
	if not astray:
		return
	# Every number runs by itself from pose to pose and never further than the two poses say. What two poses allow lies between them as well.
	var slopes := _slopes(times, poses)
	var left := [] # what the numbers do not say; so each pose is met exactly
	for i in times.size():
		var again: Array = write.call(poses[i])
		left.append(range(bones.size()).map(func(b: int) -> Quaternion: return (again[b].inverse() * turns[i][b]).normalized()))
	for bone: int in bones:
		made[bone] = []
	for i in times.size() - 1:
		var long := times[i + 1] - times[i]
		var looks := maxi(1, ceili(long * 60.0))
		for look in looks + (1 if i == times.size() - 2 else 0):
			var t := float(look) / looks
			var now := PackedFloat32Array()
			for n in poses[i].size():
				now.append(_between(poses[i][n], poses[i + 1][n], slopes[i][n] * long, slopes[i + 1][n] * long, t))
			var there: Array = write.call(now)
			for b in bones.size():
				var q: Quaternion = turns[i][b] if look == 0 else turns[i + 1][b] if look == looks else there[b] * left[i][b].slerp(left[i + 1][b], t)
				made[bones[b]].append([lerpf(times[i], times[i + 1], t) if look < looks else times[i + 1], q.normalized()])


static func _between(a: float, b: float, out_of: float, into: float, t: float) -> float:
	var t2 := t * t
	var t3 := t2 * t
	return (2 * t3 - 3 * t2 + 1) * a + (t3 - 2 * t2 + t) * out_of + (3 * t2 - 2 * t3) * b + (t3 - t2) * into


## How fast each number passes through each pose, so that it never overshoots (Fritsch and Carlson). At both ends, and where it turns back, it stands still.
static func _slopes(times: PackedFloat64Array, poses: Array[PackedFloat32Array]) -> Array[PackedFloat32Array]:
	var all: Array[PackedFloat32Array] = []
	for i in times.size():
		var now := PackedFloat32Array()
		now.resize(poses[i].size())
		if i > 0 and i < times.size() - 1:
			var before := times[i] - times[i - 1]
			var after := times[i + 1] - times[i]
			for n in now.size():
				var a := (poses[i][n] - poses[i - 1][n]) / before
				var b := (poses[i + 1][n] - poses[i][n]) / after
				if a * b > 0.0:
					var u := 2.0 * after + before
					var v := after + 2.0 * before
					now[n] = (u + v) / (u / a + v / b)
		all.append(now)
	return all
