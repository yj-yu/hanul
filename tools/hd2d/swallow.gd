extends "guest_grain.gd"

## Home.hsav. --swallow-tower for the upper window, --swallow-pointer
## for pointing, --swallow-miss for a missed flame before a second attempt.
## --swallow-road stops at departure. --swallow-resume starts from that save.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 265:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	var tower := "--swallow-tower" in args
	var pointer := "--swallow-pointer" in args
	match t:
		5: defer_prompt()
		9: tap(KEY_V)
		15: snap("lane")
		19: grain_key()
		40: snap("cord")
		48: tap(KEY_E)
		58: snap("cot")
		67: tap(KEY_UP)
		76: snap("story")
	if t < 80: return false
	if "--swallow-resume" in args: t += 78
	elif t >= 96 and "--swallow-miss" in args:
		if t == 96: tap(KEY_DOWN)
		if t == 109: snap("miss")
		if t < 116: return false
		t -= 20
	match t:
		85: tap(KEY_E)
		92: snap("valley")
		96:
			if pointer: grain_hit(Vector2(231,138))
			else: tap(KEY_UP)
		103: snap("wind")
		110: snap("fire")
		113:
			if pointer: grain_hit(Vector2(366,131 if tower else 201))
			else: tap(KEY_UP if tower else KEY_DOWN)
		121: snap("fork")
		129: snap("window")
		139: snap("perch")
		148: tap(KEY_ESCAPE if "--swallow-defer" in args else KEY_E)
		154: snap("rider")
		156: tap(KEY_F5)
		159:
			if "--swallow-road" in args or "--swallow-defer" in args: finish("pause", 1)
		163: tap(KEY_E)
		168: tap(KEY_4)
		174: snap("road")
		181: snap("travel")
		198: snap("answer")
		200: tap(KEY_F5)
		207: tap(KEY_E)
		215: snap("hearth")
		219: tap(KEY_E)
		227: snap("home")
		232: finish("window", 1)
	return false
