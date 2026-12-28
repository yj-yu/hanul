extends "guest_grain.gd"

## Disposable profile only, F5 writes a quick save. Run with --fixed-fps 12
## (or 6 with --six). Use --drifter for the alternate route. No test world
## or seed override. Pick a person by reading the visible roster.
var resident_step := 1 if "--six" in args else 2
var drifter := "--drifter" in args
var picked_at := -1
var scene_t := -1
var location := ""

func choose_resident() -> bool:
	var titles := ["유랑", "Drifter"] if drifter else ["군주", "Ruler"]
	for cell: Label in current_scene.find_children("*", "Label", true, false):
		if cell.is_visible_in_tree() and cell.text in titles:
			var pos := cell.get_global_rect().get_center()
			print(frame, " selected ", cell.text, " at ", pos)
			grain_hit(pos)
			return true
	return false

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 325 * resident_step:
		finish("timeout", 1)
		return false
	if not current_scene: return false
	if location != current_scene.scene_file_path:
		location = current_scene.scene_file_path
		print(frame, " location ", location)
		scene_t = frame
	if (frame - scene_t) % resident_step != 0: return false
	var t := int((frame - scene_t) / resident_step)
	if location.ends_with("Title.tscn"):
		match t:
			12, 21, 28: tap(KEY_ENTER)
	elif location.ends_with("HeroSetup.tscn"):
		if t == 8: tap(KEY_TAB)
		if picked_at < 0 and t >= 14 and t % 2 == 0:
			if choose_resident(): picked_at = t
			elif t >= 100: finish("missing role", 1)
			else: tap(KEY_PAGEDOWN)
		if picked_at >= 0:
			match t - picked_at:
				5: snap("people")
				11: tap(KEY_ENTER)
	elif location.ends_with("Campaign.tscn"):
		match t:
			12: snap("story")
			16: grain_hit(Vector2(74,334))
			22: snap("gate")
			27: snap("first")
		if drifter:
			match t:
				29: tap(KEY_E)
				36: snap("stop")
				41: tap(KEY_Q)
				48: snap("agenda")
				52: tap(KEY_ESCAPE)
				58: snap("back")
				63: tap(KEY_ESCAPE)
				71: snap("map")
				81: tap(KEY_ENTER)
				90: snap("again")
				101: snap("stay")
				104: tap(KEY_F5)
				110: finish("revisit",1)
		else:
			match t:
				40: snap("street")
				61: snap("turn")
				84: snap("square")
				112: snap("door")
				114: tap(KEY_F5)
				120: tap(KEY_E)
				132: snap("inside")
				134: tap(KEY_E)
				156: snap("talk")
				163: finish("meeting",1)
	return false
