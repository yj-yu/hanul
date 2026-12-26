extends "guest_grain.gd"

## Disposable 19 (Nakunseong) or return (Taegyeong) quick slot, --campaign
## --load=quick --speed=0 --fields. Fixed 6 fps, or 12 with --road-twelve.
## --road-click targets the first lamp on the return to Taegyeong at default zoom.
## --road-cancel interrupts with movement, resumes, then exits and re-enters.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 350:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--road-twelve" in args:
		if t % 2: return false
		t >>= 1
	if t == 5: defer_prompt()
	match t:
		8: snap("start")
		9: tap(KEY_4)
		21: snap("arrive")
		24:
			if "--road-click" in args: grain_hit(Vector2(183, 273))
			else: tap(KEY_E)
		33: snap("go")
	if "--road-cancel" in args:
		match t:
			34: press(KEY_A, true)
			36: press(KEY_A, false)
			40: snap("halt")
			46: tap(KEY_E)
			124: tap(KEY_ESCAPE)
			128: snap("return")
			132: tap(KEY_E)
			138: snap("revisit")
			142: finish("revisit", 1)
	match t:
		44: snap("path")
		53: snap("porch")
		62: snap("gate")
		72: snap("inside")
		84: snap("street")
		98: snap("square")
		109: snap("centre")
		112: tap(KEY_F5)
		117: snap("finish")
		120:
			if "--road-cancel" not in args: finish("arrival", 1)
	return false
