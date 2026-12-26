extends "guest_grain.gd"

## Begin from a disposable copy of Filed.hsav. 6 FPS, 1280 x 720.
## --ember-pack takes both. --ember-drag uses a pointer. --ember-rest
## saves at departure. --ember-return starts at that save to watch the ride.
func pull_bundle(t: int, right: bool) -> void:
	var m: InputEventMouse
	if t == 0 or t == 12:
		m = InputEventMouseButton.new()
		m.button_index = MOUSE_BUTTON_LEFT
		m.pressed = t == 0
	else:
		m = InputEventMouseMotion.new()
		m.button_mask = MOUSE_BUTTON_MASK_LEFT
	var u := t / 12.0
	m.position = Vector2(324,176).lerp(Vector2(474 if right else 166,180), u) - Vector2(0,46*sin(u*PI))
	root.push_input(m, true)

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 220:
		finish("timeout",1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	var pack := "--ember-pack" in args
	match t:
		5: defer_prompt()
		9: tap(KEY_V)
		15: snap("lane")
		19: grain_key()
		40: snap("cord")
		48: tap(KEY_E)
		56: snap("kitchen")
	if t < 60: return false
	if "--ember-return" in args: t += 56
	if t >= 63 and t <= 75 and "--ember-drag" in args:
		pull_bundle(t-63, not pack)
		if t == 70: snap("lift")
		return false
	match t:
		65: tap(KEY_RIGHT if pack else KEY_LEFT)
		74: snap("other")
		80:
			if "--ember-drag" not in args: tap(KEY_LEFT if pack else KEY_RIGHT)
		89: snap("choice")
		97: tap(KEY_ESCAPE if "--ember-cancel" in args else KEY_E)
		106: snap("result")
		110: tap(KEY_F5)
		114:
			if "--ember-rest" in args or "--ember-cancel" in args: finish("set down",1)
		121: tap(KEY_E)
		125: snap("departure")
		128:
			if pack: finish("packed",1)
			else: tap(KEY_4)
		134: snap("ride")
		146: snap("arrival")
		165: snap("family")
		169: tap(KEY_F5)
		173: tap(KEY_E)
		181: snap("home")
		188: finish("hearth",1)
	return false
