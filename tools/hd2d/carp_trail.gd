extends "guest_grain.gd"

## Input only. Start with a disposable quick slot from the Taegyeong road.
## --campaign --load=quick --speed=0 --fields at 6fps or --carp-twelve at 12fps.
## --carp-back starts on the saved arrival. --carp-alone is the no-advice control.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 365:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--carp-twelve" in args:
		if t % 2: return false
		t >>= 1
	if t == 5: defer_prompt()
	if "--carp-back" in args:
		match t:
			10: snap("gate")
			13: shift_e()
			22: snap("away")
			23: press(KEY_A, true)
			26: press(KEY_A, false)
			30: snap("apart")
			32: tap(KEY_F5)
			37: shift_e()
			49: snap("swim")
			89: snap("exit")
			93: tap(KEY_F5)
			98: finish("revisit", 1)
		return false
	match t:
		8: snap("road")
		9: tap(KEY_4)
		17:
			if "--carp-alone" in args: tap(KEY_SPACE)
		23: snap("halt")
		24: tap(KEY_F5)
		29:
			if "--carp-click" in args:
				print(frame, " click carp")
				grain_hit(Vector2(345, 152))
			else: shift_e()
		32: snap("wake")
		43:
			snap("fish")
			if "--carp-alone" in args: finish("no guide", 1)
		51, 53: tap(KEY_PAGEUP)
		64: snap("bend")
		71: snap("gate")
		77: snap("fork")
		85, 87: tap(KEY_PAGEDOWN)
		97: snap("turn")
		118: snap("exit")
		126:
			if "--carp-depart" in args: tap(KEY_E)
		132: snap("end")
		135: tap(KEY_F5)
		141: finish("carp", 1)
	return false
