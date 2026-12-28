extends "guest_grain.gd"

## Input only. Use --campaign --load=quick --speed=0 --fields and a disposable
## copy of moon-ford.hsav (writes F5), or moon-return.hsav with --ford-return.
## --fixed-fps 6 by default. At 12 fps pass --ford-twelve. The low graphics,
## English --flat-exploration branch takes --ford-shallows and the first save.

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 310:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--ford-twelve" in args:
		if t % 2: return false
		t >>= 1
	if "--ford-return" in args:
		match t:
			5: defer_prompt()
			10: snap("begin")
			14: grain_hit(Vector2(400,263))
			24: snap("cross")
			35: snap("far")
			48: snap("card")
			56: tap(KEY_ESCAPE)
			61: snap("end")
			65: finish("walk", 1)
		return false
	if "--ford-shallows" in args:
		match t:
			5: defer_prompt()
			10: snap("begin")
			12: grain_hit(Vector2(212,274))
			16: snap("water")
			20: grain_hit(Vector2(138,257))
			32: snap("walk")
			53: snap("card")
			57: tap(KEY_ESCAPE)
			63: snap("closed")
			65: finish("end", 1)
		return false
	match t:
		5: defer_prompt()
		10: snap("begin")
		12: grain_hit(Vector2(169,177))
		21: snap("cross")
		28: snap("west")
		39: snap("card")
		44: tap(KEY_1)
		47: snap("cast")
		55: tap(KEY_3)
		68: snap("harvest")
		71: tap(KEY_1)
		74: tap(KEY_R)
		85: snap("back")
		92: snap("road")
		95: tap(KEY_3)
		107: snap("bridge")
		114: tap(KEY_SPACE)
		117: tap(KEY_F5)
		121: snap("end")
		125: finish("walk", 1)
	return false
