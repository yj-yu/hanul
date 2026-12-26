extends "guest_grain.gd"

## Input only. Start paused at 6 fps in --fields with a disposable quick copy
## of moon-salter.hsav. --salter-back loads the first take's F5, --salter-gift
## checks the alternative. --salter-town uses the first F5 and enters town. Add --salter-twelve at 12 fps.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 260:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--salter-twelve" in args:
		if t % 2: return false
		t >>= 1
	if t == 5: defer_prompt()
	if t == 10: snap("gate")
	if "--salter-town" in args:
		match t:
			12: tap(KEY_E)
			19: snap("inside")
			23: tap(KEY_4)
			31, 36: tap(KEY_ENTER)
			45: tap(KEY_SPACE)
			49: snap("street")
			52: tap(KEY_ESCAPE)
			59: snap("again")
			62: grain_hit(Vector2(385, 181))
			69, 71, 73 when "--salter-zoom" in args: tap(KEY_PAGEUP)
			77: snap("meet")
			86: tap(KEY_E)
			94: snap("meal")
			101: finish("town", 1)
	elif "--salter-back" in args:
		match t:
			12: tap(KEY_R)
			18, 20, 23: tap(KEY_PAGEUP)
			25: snap("back")
			26: tap(KEY_E)
			28: tap(KEY_4)
			36, 41: tap(KEY_ENTER)
			50: tap(KEY_SPACE)
			56: snap("morning")
			66: tap(KEY_E)
			70: snap("receive")
			76: tap(KEY_E)
			78: tap(KEY_F5)
			81: snap("late")
			85: finish("collect", 1)
	elif "--salter-gift" in args:
		match t:
			14: tap(KEY_M)
			20: snap("gift")
			23: tap(KEY_E)
			32: snap("inside")
			35: finish("gift", 1)
	else:
		match t:
			17:
				if "--salter-key" in args: tap(KEY_R)
				else: grain_hit(Vector2(385, 181))
			26, 29, 32: tap(KEY_PAGEUP)
			35: tap(KEY_R)
			39: snap("quote")
			48: tap(KEY_E)
			52: snap("first")
			62: snap("wet")
			64: tap(KEY_E)
			66: tap(KEY_F5)
			73: snap("saved")
			76: finish("salter", 1)
	return false
