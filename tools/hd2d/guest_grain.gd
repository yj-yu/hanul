extends "inn_tale.gd"

## Use a disposable quick save (the choir or the hush at Baeksu) with --speed=0,
## --fixed-fps 6. Pass --grain-watch to wait until midnight or --grain-one for
## the minimum ration. --grain-defer walks away before the payment.
## --grain-altar begins with the untouched altar and walks back to the gate.
var from_altar := "--grain-altar" in args
var at_altar := -1
var revisit := "--grain-return" in args
var watch := "--grain-watch" in args
var minimum := "--grain-one" in args
var leave := "--grain-defer" in args
var pointer_mode := "--grain-click" in args

func grain_key() -> void:
	for down in [true, false]:
		var k := InputEventKey.new()
		k.keycode = KEY_E
		k.physical_keycode = KEY_E
		k.ctrl_pressed = true
		k.pressed = down
		Input.parse_input_event(k)

func grain_hit(p: Vector2) -> void:
	for down in [true, false]:
		var k := InputEventMouseButton.new()
		k.position = p
		k.button_index = MOUSE_BUTTON_LEFT
		k.pressed = down
		root.push_input(k, true)

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 405:
		finish("blocked", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if from_altar:
		if t == 11: tap(KEY_V)
		if t == 20: shift_e()
		if at_altar < 0 and visible_control("SiteActions"): at_altar = frame
		if at_altar < 0: return false
		match frame - at_altar:
			5: tap(KEY_E)
			34: tap(KEY_1)
			55: tap(KEY_E)
			97: snap("soldier")
			103: grain_key()
		# Keep the main input schedule once the party reaches the scales.
		t = frame - at_altar - 116
		if t < 26: return false
	if revisit:
		match t:
			5: defer_prompt()
			9: tap(KEY_V)
			16: snap("return")
			20: grain_key()
			32: snap("hum")
			48: snap("birds")
			66: tap(KEY_ESCAPE)
			72: tap(KEY_F5)
			79: finish("return", 1)
		return false
	match t:
		9: tap(KEY_V)
		16: snap("request")
		18:
			if pointer_mode: grain_hit(Vector2(320, 285))
			else: grain_key()
		29: snap("gate")
		32:
			if pointer_mode: grain_hit(Vector2(222 if minimum else 402, 285))
			else: tap(KEY_1 if minimum else KEY_2)
		45: snap("preview")
		48:
			if leave: tap(KEY_ESCAPE)
			elif pointer_mode: grain_hit(Vector2(320, 309))
			else: tap(KEY_E)
		53: snap("sack")
		60: snap("rice")
		69: snap("reply")
	if watch:
		match t:
			71: tap(KEY_E)
			74: tap(KEY_4)
			83: snap("watch")
			86, 91: defer_prompt()
			100: snap("midnight")
			108: snap("after")
	match t - (40 if watch else 0):
		72:
			if not leave: tap(KEY_ESCAPE)
		76: tap(KEY_ESCAPE)
		81: tap(KEY_F5)
		88: tap(KEY_Z)
		94: snap("book")
		96: finish("grain", 1)
	return false
