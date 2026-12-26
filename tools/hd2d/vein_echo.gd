extends "inn_tale.gd"

## An isolated copy of the Baeksu save after the moonbird brought the army to the pass.
## --vein-purse, --vein-defer or --vein-revisit. Uses F5 after leaving the field.
var at := -1
var revisit := "--vein-revisit" in args
var purse := "--vein-purse" in args
var click_jar := "--vein-click" in args
var defer := "--vein-defer" in args

# Click the jar itself, then the explicit order below. Default 640x360 logical view.
func hit_jar(point: Vector2) -> void:
	for down in [true, false]:
		var hit := InputEventMouseButton.new()
		hit.pressed = down
		hit.button_index = MOUSE_BUTTON_LEFT
		hit.position = point
		root.push_input(hit, true)
	print(frame, " click ", point)

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 245:
		snap("blocked")
		finish("blocked", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if t == 11: tap(KEY_V)
	if t == 20: shift_e()
	if revisit:
		match t:
			51: snap("return")
			70: snap("echo")
			74: tap(KEY_E)
			93: snap("again")
			98: tap(KEY_ESCAPE)
			104: tap(KEY_ESCAPE)
			111: tap(KEY_F5)
			124: finish("revisit", 1)
		return false
	if at < 0 and visible_control("SiteActions"): at = frame
	if at < 0: return false
	match frame - at:
		3: snap("arrive")
		5: tap(KEY_E)
		16: snap("pulse")
		30: snap("request")
		34:
			if click_jar: hit_jar(Vector2(235, 155))
			else: tap(KEY_2 if purse else KEY_1)
		50: snap("preview")
		55:
			if click_jar: hit_jar(Vector2(320, 309))
			else: tap(KEY_ESCAPE if defer else KEY_E)
		71: snap("answer")
		91: snap("voices")
		98:
			if not defer: tap(KEY_ESCAPE)
		105: tap(KEY_ESCAPE)
		113: tap(KEY_F5)
		119: tap(KEY_Z)
		126: snap("book")
		130: finish("vein", 1)
	return false
