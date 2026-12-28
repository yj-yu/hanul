extends "guest_grain.gd"

## Use an isolated quick slot from a successful grain escort on the campaign map.
## 1280x720 --fixed-fps 12 -- --campaign --load=quick --speed=0 --twelve
## Remove --twelve for 6 fps. No direct calls to the town or to the simulation.
var stride := 2 if "--twelve" in args else 1
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 340 * stride:
		snap("timeout")
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	if (frame - started) % stride: return false
	match int((frame - started) / stride):
		12: tap(KEY_V)
		21: snap("gate")
		24: tap(KEY_E)
		36: snap("town")
		39: shift_e()
		56: snap("speak")
		62: tap(KEY_E)
		89: snap("walk")
		114: snap("stall")
		119: tap(KEY_F)
		127: snap("paid")
		134: shift_e()
		141: snap("approach")
		150: snap("door")
		159: snap("room")
		173: snap("named")
		186: tap(KEY_E)
		195: snap("path")
		217: snap("talk")
		227: tap(KEY_ESCAPE)
		232: snap("back")
		236: tap(KEY_ESCAPE)
		248: snap("street")
		252: tap(KEY_E)
		265: snap("return")
		272: tap(KEY_F5)
		280: finish("a shift under one roof", 1)
	return false
