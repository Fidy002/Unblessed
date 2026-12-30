@tool
extends Node3D
## In its hands is what belongs to the movement that is open: for Maul/Side the maul.

var folder := " "


func _process(_delta: float) -> void:
	var player := get_node_or_null("Animations") as AnimationPlayer
	if player == null:
		return
	var open := String(player.assigned_animation)
	var now := open.get_slice("/", 0) if "/" in open else ""
	if now == folder:
		return
	folder = now
	for hold in find_children("*", "BoneAttachment3D", true, false):
		hold.visible = String(hold.name).begins_with(folder if folder else "Cleaver")
