extends "guest_grain.gd"

## Isolated profile. Open a quick save after a cart battle on the campaign map.
## 1280×720 --fixed-fps 6 -- --campaign --load=quick --speed=0
## --work accepts a shift after the walk. --twelve for 12 fps, --decline for Esc, --watch-only to let the street run itself.
var stride := 2 if "--twelve" in args else 1
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 250 * stride:
		snap("timeout")
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started=frame
	if (frame - started) % stride: return false
	var u := int((frame - started) / stride)
	match u:
		10: snap("map")
		12: tap(KEY_V)
		21: snap("gate")
		24: tap(KEY_E)
		36: snap("town")
		39:
			if "--watch-only" not in args: shift_e()
		47: snap("meet")
		56: snap("speak")
		62:
			if "--watch-only" not in args: tap(KEY_ESCAPE if "--decline" in args else KEY_E)
		70: snap("go")
		85: snap("turn")
		98: snap("walk")
		112: snap("counter")
		116: snap("late")
		121: snap("offer")
		125:
			if "--work" in args: tap(KEY_F)
		132: snap("paid")
		141: tap(KEY_F5)
		152: snap("after")
		156: finish("through the town", 1)
	return false
