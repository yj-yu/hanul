extends "guest_grain.gd"

# From the first-road square save. Use --fixed-fps 6 or --fixed-fps 12
# with --star-twelve after --. Only window inputs advance the journey.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 680:
		finish("timeout",1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started=frame
	var t := frame - started
	if "--star-twelve" in OS.get_cmdline_user_args():
		if t % 2: return false
		t >>= 1
	match t:
		9: snap("load")
		12: tap(KEY_V)
		20: snap("revisit")
		25: tap(KEY_E)
		36: snap("inside")
		41: shift_e()
		50: snap("walk")
		68: snap("speak")
		80: tap(KEY_E)
		88: snap("follow")
		102: snap("outside")
		124: snap("road")
		150: snap("sign")
		154: tap(KEY_E)
		162: snap("out")
		164: tap(KEY_4)
		182: snap("arrival")
		187: tap(KEY_E)
		201: snap("toSite")
		221: snap("near")
		245: snap("site")
		253: tap(KEY_E)
		261: snap("card")
		267: tap(KEY_E)
		275: snap("result")
		280: tap(KEY_ESCAPE)
		284: snap("ridge")
		286: tap(KEY_F5)
		292: snap("save")
		296: finish("directions", 1)
	return false
