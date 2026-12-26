extends "guest_grain.gd"

## Run on an isolated copy of Supper at Baeksu, --speed=0 --fixed-fps 6.
## --seal-decline returns the original letter. Continue the march from quick
## save with --seal-travel, then use --seal-visit or --seal-note at Cheongha.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 210:
		finish("blocked", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if t == 5: defer_prompt()
	if "--seal-travel" in args:
		if t == 9: tap(KEY_4)
		if t > 10 and t < 76 and t % 5 == 3: defer_prompt()
		match t:
			20: snap("march")
			48: snap("road")
			70: snap("town")
			78: tap(KEY_F5)
			85: finish("travel", 1)
		return false
	if t == 9: tap(KEY_V)
	if "--seal-return" in args:
		match t:
			22: snap("memory")
			38: tap(KEY_ESCAPE)
			43: tap(KEY_F5)
			51: finish("return", 1)
		return false
	if t == 20: grain_key()
	if "--seal-visit" in args or "--seal-note" in args:
		match t:
			16: snap("gate")
			37: snap("offer")
			42:
				if "--seal-pointer" in args: grain_hit(Vector2(320, 309 if "--seal-note" in args else 285))
				else: tap(KEY_2 if "--seal-note" in args else KEY_E)
			53: snap("answer")
			60, 65: tap(KEY_ESCAPE)
			71: tap(KEY_F5)
			77: tap(KEY_Z)
			83: snap("chronicle")
			86: finish("visit", 1)
		return false
	match t:
		43: snap("birds")
		47: tap(KEY_E)
		51: snap("bowl")
		65: snap("gate")
		68: tap(KEY_E)
		74: snap("letter")
		77: tap(KEY_2 if "--seal-decline" in args else KEY_1)
		81: snap("result")
		84: tap(KEY_ENTER)
		92: snap("hand")
		98: tap(KEY_ESCAPE if "--seal-decline" in args else KEY_E)
		103:
			if "--seal-decline" in args: tap(KEY_ESCAPE)
		108: snap("map")
		110: tap(KEY_F5)
		117: finish("seal", 1)
	return false
