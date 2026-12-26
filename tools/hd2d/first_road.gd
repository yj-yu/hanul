extends "guest_grain.gd"

## Disposable profile, 1280x720, --fixed-fps 6 (or 12 with --road-twelve).
## --campaign --hero=core:culture/cheonwon --speed=0 --seed=7
## --road-map goes via Q, the map and a neighbouring pin. --road-turn stops
## in front of the gate, then changes destination. F5 writes to the test profile.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 480:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--road-twelve" in args:
		if t % 2: return false
		t >>= 1
	match t:
		9: snap("prologue")
		12: grain_hit(Vector2(74,334))
		18: snap("first")
	if "--road-map" in args:
		match t:
			20: tap(KEY_Q)
			24: snap("sheet")
			26: tap(KEY_ESCAPE)
			29: snap("gate")
			32: tap(KEY_ESCAPE)
			37: snap("map")
			40: grain_hit(Vector2(181,164))
	elif "--road-turn" in args:
		match t:
			24: grain_hit(Vector2(504,282))
			26: tap(KEY_V)
			36: snap("stopped")
			40: grain_hit(Vector2(136,90))
	else:
		match t:
			31: Input.warp_mouse(Vector2(272,180))
			37: snap("lit")
			40: grain_hit(Vector2(136,90))
	match t:
		48: snap("walk")
		64: snap("half")
		85: snap("outside")
		92: snap("exit")
		96: tap(KEY_E)
		103: snap("after")
		105: tap(KEY_3)
		114: snap("road")
		128: snap("arrival")
		134: tap(KEY_E)
		149: snap("inbound")
		164: snap("gatehouse")
		181: snap("inside")
		202: snap("square")
		209: tap(KEY_F5)
		215: snap("saved")
		219: finish("first road",1)
	return false
