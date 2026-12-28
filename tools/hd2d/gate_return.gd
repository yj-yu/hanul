extends "guest_grain.gd"

## Isolated profile only. Sends normal campaign inputs, including F5.
## 1280x720, --fixed-fps 12 (or 6 with --six), --campaign --speed=0
## --hero=core:culture/cheonwon --seed=7 --roof-walk for a fresh walk to market.
## --load=quick --fields with a Bukgwan student to return or --leave-course to depart.
var roof_walk := "--roof-walk" in args
var leave_course := "--leave-course" in args
var gate_step := 1 if "--six" in args else 2

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 290 * gate_step:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	if (frame - started) % gate_step != 0: return false
	var t := int((frame - started) / gate_step)
	if roof_walk:
		match t:
			10: grain_hit(Vector2(74, 334))
			18: snap("first")
			22: Input.warp_mouse(Vector2(760, 294))
			27: snap("aim")
			30: grain_hit(Vector2(380, 147))
			37: snap("step")
			56: snap("street")
			85: snap("market")
			94: tap(KEY_E)
			98: snap("purchase")
			108: snap("end")
			110: tap(KEY_F5)
			114: finish("market", 1)
		return false
	match t:
		7: snap("first")
		12: grain_hit(Vector2(98, 90))
		31: snap("walk")
		65: snap("post")
		69: tap(KEY_E)
		78: snap("ask")
		84: tap(KEY_2 if leave_course else KEY_ESCAPE)
	if leave_course:
		match t:
			90: snap("depart")
			94: tap(KEY_F5)
			98: tap(KEY_3)
			113: snap("road")
			148: snap("land")
			151: finish("depart", 1)
	else:
		match t:
			89: snap("stay")
			94: tap(KEY_V)
			113: snap("back")
			140: snap("wall")
			158: snap("gate")
			177: snap("street")
			195: snap("master")
			199: tap(KEY_F5)
			203: finish("home", 1)
	return false
