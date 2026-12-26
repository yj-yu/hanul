extends SceneTree
## Direct charge at 24 fps. Use 12 fps for the withdrawal and automatic resolution branches.
## Launch with --script from the client project and pass the game flags after --.
var frame := 0
var retreat := false
var auto_victory := false
var meal := ""
var offered := -1

func _initialize() -> void:
	retreat = "--capture-extract" in OS.get_cmdline_user_args()
	auto_victory = "--capture-auto-victory" in OS.get_cmdline_user_args()
	for option in OS.get_cmdline_user_args():
		if option.begins_with("--kitchen="):
			meal = "Kitchen" + option.trim_prefix("--kitchen=").capitalize()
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

var fought := false
var finish := 3600
var returned := -1
var last_scene := ""

func _process(_delta: float) -> bool:
	frame += 1
	if frame == finish + 1:
		unload_current_scene()
	if frame >= finish + 13:
		return true
	if current_scene == null:
		return false
	if last_scene != current_scene.scene_file_path:
		last_scene = current_scene.scene_file_path
		print(frame, " ", last_scene)
		if last_scene.ends_with("/Battle.tscn"):
			fought = true
		elif fought and last_scene.ends_with("/Campaign.tscn"):
			returned = frame
			finish = frame + (126 if retreat else 219)
	if meal != "":
		if offered < 0 and root.find_child(meal, true, false) != null:
			offered = frame
			finish = offered + 180
			print("kitchen at ", offered)
		if offered >= 0:
			pointer_step(meal, frame - offered - 54)
			pointer_step("WitnessRelations", frame - offered - 122)
	elif returned > 0:
		pointer_step("WitnessRelations", frame - returned - (68 if retreat else 126))
	if frame % 120 == 0:
		print("frame ",frame)
	if auto_victory:
		if meal == "":
			finish = 160
		elif offered < 0:
			finish = 330
		match frame:
			14,23: tap(KEY_DOWN)
			35: tap(KEY_ENTER)
			53,72: tap(KEY_A)
	elif retreat:
		pointer_step("SelectedSquadCamera", frame - 126)
		match frame:
			14: tap(KEY_DOWN)
			42,65: tap(KEY_ENTER)
			85: tap(KEY_TAB)
			90: tap(KEY_MINUS)
			103: tap(KEY_QUOTELEFT)
			118:
				key(KEY_B, true, true)
				key(KEY_B, false, true)
			135: tap(KEY_O)
			151: tap(KEY_MINUS)
			170: tap(KEY_MINUS)
			205: tap(KEY_TAB)
			240: tap(KEY_HOME)
	elif not fought:
		match frame:
			22: tap(KEY_DOWN)
			92: tap(KEY_ENTER)
			133: tap(KEY_ENTER)
	elif last_scene.ends_with("/Battle.tscn"):
		match frame:
			162: tap(KEY_F1)
			170: tap(KEY_O)
			180: tap(KEY_F8)
			186: tap(KEY_F8)
			193:
				key(KEY_BRACKETLEFT, true, true)
				key(KEY_BRACKETLEFT, false, true)
			207: key(KEY_D, true)
			250: tap(KEY_Q)
			279:
				key(KEY_D, false)
				key(KEY_SPACE, true)
			301: tap(KEY_R)
			346: tap(KEY_E)
			375: tap(KEY_BRACKETRIGHT)
			400: tap(KEY_MINUS)
			465:
				key(KEY_SPACE, false)
				tap(KEY_F3)
			502: tap(KEY_F8)
			523: tap(KEY_BRACKETLEFT)
			555: tap(KEY_F8)
			580:
				key(KEY_K, true, true)
				key(KEY_K, false, true)
			637: tap(KEY_TAB)
			665: tap(KEY_MINUS)
			749: tap(KEY_MINUS)
			890: tap(KEY_HOME)
			967: tap(KEY_BRACKETRIGHT)
			1230: tap(KEY_BRACKETLEFT)
			1530: tap(KEY_F8)
	return false

func pointer_step(target: String, step: int) -> void:
	if step < 0 or step > 2:
		return
	var button := root.find_child(target, true, false) as Button
	if button == null or not button.is_visible_in_tree() or button.disabled:
		print("Button unavailable ", target)
		return
	var pointer: InputEventMouse
	if step == 0:
		pointer = InputEventMouseMotion.new()
	else:
		var click := InputEventMouseButton.new()
		click.button_index = MOUSE_BUTTON_LEFT
		click.pressed = step == 1
		pointer = click
	pointer.position = button.get_global_rect().get_center()
	root.push_input(pointer, true)
	print(frame, " ", target, " ", step)
