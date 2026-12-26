extends "guest_grain.gd"

## Isolate user data. Records the actual tactical fight, then writes the quick slot at the gate.
## 1280x720, --fixed-fps 12 -- --campaign --hero=core:culture/cheonwon --speed=0 --seed=7 --lang=ko --watch-twelve
## Omit --watch-twelve at 6 fps. Add --charge for a different order, --saved to start at the map.
var battle_at := -1
var back_at := -1
var stride := 2 if "--watch-twelve" in args else 1

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 310 * stride:
		snap("timeout")
		finish("timeout",1)
		return false
	if not current_scene: return false
	if current_scene.scene_file_path.ends_with("/Battle.tscn"):
		if battle_at < 0: battle_at = frame
		if (frame - battle_at) % stride: return false
		var u := int((frame - battle_at) / stride)
		match u:
			5: snap("battle")
			9:
				if "--charge" in args: tap(KEY_F1)
				else: tap(KEY_F2)
			11: press(KEY_D if "--charge" in args else KEY_A, true)
			13: tap(KEY_O)
			17:
				if "--charge" not in args: press(KEY_A, false)
				snap("first")
			18:
				if "--charge" in args: tap(KEY_F1)
				else: tap(KEY_Q)
			24: snap("clash")
			28:
				if "--charge" not in args: tap(KEY_N)
			31:
				snap("line")
				Input.warp_mouse(Vector2(425, 166))
			33: press(KEY_SPACE,true)
			43:
				if "--charge" in args: press(KEY_D, false)
			46: snap("rush")
			52: tap(KEY_E)
			58: snap("foes")
			65: press(KEY_SPACE,false)
			72: snap("camp")
			78: tap(KEY_Q)
			89: snap("later")
			102: snap("last")
			111: snap("result")
			119: tap(KEY_ENTER)
			135: tap(KEY_ENTER)
		return false
	if not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if battle_at >= 0:
		if back_at < 0: back_at = frame
		if (frame - back_at) % stride: return false
		match int((frame - back_at) / stride):
			10: snap("return")
			19: tap(KEY_F5)
			26: tap(KEY_E)
			38: snap("town")
			45: finish("battle and home",1)
		return false
	if started < 0: started=frame
	if (frame - started) % stride: return false
	match int((frame - started) / stride):
		9: snap("start")
		12:
			if "--saved" in args: tap(KEY_V)
			else: grain_hit(Vector2(74,334))
		22: snap("gate")
		26:
			if "--click" in args: grain_hit(Vector2(252,160))
			else: tap(KEY_B)
		37: snap("walk")
		51: snap("escort")
		74: snap("post")
		82: tap(KEY_E if "--confirm-e" in args else KEY_B)
		94: snap("check")
		112:
			snap("miss")
			finish("no fight",1)
	return false
