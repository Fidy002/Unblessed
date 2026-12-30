@tool
extends Node3D
## In its hands is what belongs to the movement that is open: for Maul/Side the maul.

## What it holds in all others, and for the hero also for those that say it in front of a _, like Bow_Draw.
@export var usual: PackedStringArray = ["Cleaver"]

var folder := " "


func _process(_delta: float) -> void:
	var player := get_node_or_null("Animations") as AnimationPlayer
	if player == null:
		return
	var open := String(player.assigned_animation)
	var now := open.get_slice("/", 0) if "/" in open else open.get_slice("_", 0) if open.begins_with("Bow_") or open.begins_with("Crossbow_") else ""
	if now == folder:
		return
	folder = now
	for hold in find_children("*", "BoneAttachment3D", true, false):
		var held := String(hold.name)
		hold.visible = held.begins_with(folder) if folder else Array(usual).any(func(one: String) -> bool: return held.begins_with(one))
