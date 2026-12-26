extends "guest_grain.gd"

## Use a disposable quick copy of the morning after the carp supper.
## 6 fps, or --guide-twelve at 12 fps. Start with --campaign --load=quick --speed=0 --fields.
## --guide-break tests walking away then rejoining. --guide-back starts at
## the first take's F5, follows the planted marker to the exit and presses E.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 350:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--guide-twelve" in args:
		if t % 2: return false
		t >>= 1
	if "--guide-break" in args:
		match t:
			5: defer_prompt()
			13: snap("gate")
			16: shift_e()
			21: press(KEY_A, true)
			23: press(KEY_A, false)
			30: snap("apart")
			33: tap(KEY_F5)
			38: shift_e()
			48: snap("back")
			60: snap("post")
			64: tap(KEY_F5)
			70: finish("rejoin", 1)
		return false
	if "--guide-back" in args:
		match t:
			5: defer_prompt()
			12: snap("gate")
			15: shift_e()
			24: snap("trail")
			36: snap("post")
			39: tap(KEY_E)
			52: snap("walk")
			76: snap("road")
			98: snap("sign")
			107: tap(KEY_E)
			116: snap("depart")
			120: tap(KEY_F5)
			128: finish("return", 1)
		return false
	match t:
		5: defer_prompt()
		10: snap("gate")
		12, 14, 16: tap(KEY_PAGEUP)
		20: snap("zoom")
		23:
			if "--guide-click" in args: grain_hit(Vector2(352, 241))
			else: shift_e()
		29: snap("trail")
		35: snap("turn")
		43: snap("post")
		52: snap("home")
		54: tap(KEY_F5)
		63: snap("after")
		66: finish("knot", 1)
	return false
