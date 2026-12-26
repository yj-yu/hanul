extends SceneTree
## At 24 fps, exercise the normal campaign or skirmish input path with an isolated settings profile.
## Launch with --script from the client project and pass the game flags after --.
var frame := 0
var town := false
const TOWN_END := 234
const BATTLE_END := 578

func _initialize() -> void:
	town = "--campaign" in OS.get_cmdline_user_args()
	change_scene_to_file("res://scenes/Main.tscn")

func key(code: Key, pressed: bool, shift := false) -> void:
	var event := InputEventKey.new()
	event.keycode = code
	event.physical_keycode = code
	event.shift_pressed = shift
	event.pressed = pressed
	Input.parse_input_event(event)
	print(frame, " ", OS.get_keycode_string(code), " ", "down" if pressed else "up")

func tap(code: Key) -> void:
	key(code, true)
	key(code, false)

func _process(_delta: float) -> bool:
	frame += 1
	# Release playing sounds before the movie driver stops. Trim the empty tail when encoding.
	var end := TOWN_END if town else BATTLE_END
	if frame == end + 1:
		unload_current_scene()
	if frame >= end + 13:
		return true
	if town:
		match frame:
			14: tap(KEY_SPACE)
			22: key(KEY_D, true)
			52: tap(KEY_BRACKETLEFT)
			90: key(KEY_D, false)
			102: tap(KEY_PAGEUP)
			116: key(KEY_A, true)
			170: key(KEY_A, false)
			179: tap(KEY_BRACKETRIGHT)
			190: key(KEY_W, true)
			209: key(KEY_W, false)
	else:
		match frame:
			12: tap(KEY_F1)
			24: tap(KEY_O)
			41, 432:
				tap(KEY_F8)
				tap(KEY_F8)
				key(KEY_BRACKETLEFT, true, true)
				key(KEY_BRACKETLEFT, false, true)
			192: tap(KEY_F8)
			256: tap(KEY_BRACKETRIGHT)
			318: tap(KEY_MINUS)
			360: tap(KEY_BRACKETLEFT)
			512: tap(KEY_F8)
	return false
