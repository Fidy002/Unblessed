@tool
extends Node3D
## In its hands is what belongs to the movement that is open: for Maul/Side the maul.

## What it holds in all others, and in the sets of PLAIN.
@export var usual: PackedStringArray = ["Cleaver"]

const PLAIN: PackedStringArray = ["Sword", "Climb", "Own"]

var folder := " "


func _process(_delta: float) -> void:
	var player := get_node_or_null("Animations") as AnimationPlayer
	if player == null:
		return
	var open := String(player.assigned_animation)
	var now := open.get_slice("/", 0) if "/" in open else ""
	if now in PLAIN:
		now = ""
	if now == folder:
		return
	folder = now
	for hold in find_children("*", "BoneAttachment3D", true, false):
		var held := String(hold.name)
		hold.visible = held.begins_with(folder) if folder else Array(usual).any(func(one: String) -> bool: return held.begins_with(one))
