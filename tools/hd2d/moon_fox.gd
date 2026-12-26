extends "guest_grain.gd"

## Godot 1280x720, --fixed-fps 12, isolated profile (F5 writes the quick slot).
## -- --campaign --hero=core:culture/cheonwon --speed=0 --lang=ko --seed=7 --market --fox-twelve
## For a packed traveller load the 32nd release's Bukgwan save and omit --market.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 1000:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--fox-twelve" in args:
		if t % 2: return false
		t >>= 1
	var market := "--market" in args
	match t:
		9: snap("start")
		12:
			if market: grain_hit(Vector2(74,334))
			else: tap(KEY_V)
		18: snap("first")
		31: Input.warp_mouse(Vector2(272,180))
		40: grain_hit(Vector2(136,90))
		64: snap("walk")
		90: snap("post")
	if market:
		match t:
			96: shift_e()
			110: snap("home")
			135: snap("gates")
			162: snap("market")
			189: snap("stall")
			195: tap(KEY_E)
			201: snap("price")
			209: shift_e()
			230: snap("back")
			259: snap("out")
			290: snap("post2")
			308: snap("offer")
		t -= 220
	match t:
		96: shift_e()
		101: snap("after")
		104: tap(KEY_F5)
		108: tap(KEY_3)
		112: snap("ride")
		116: snap("ride2")
		120: snap("ride3")
		127: snap("land")
		137: snap("arrive")
		139: tap(KEY_E)
		153: snap("walkin")
		184: snap("inside")
		192: tap(KEY_F5)
		199: finish("moon fox", 1)
	return false
