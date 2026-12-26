extends "house_capture.gd"

## From the paused Huinmoe result, send the hero's army to Maenaru and walk inside.
## Use a disposable quick slot and --fixed-fps 12 -- --campaign --load=quick --speed=0.
## --guard-save writes F5 at the gate. --guard-street resumes that gate save.
## Add --guard-follow or --guard-turn to a gate take. Both use F5 after reaching the inn.
var folder := OS.get_environment("HEARING_OUTPUT")
var street_only := "--guard-street" in args
var turn := "--guard-turn" in args
var accompany := turn or "--guard-follow" in args
var resumed := false
var inn := -1
var gate := -1
var entry := -1

func snap(label: String) -> void:
	print(frame, " shot ", label)
	if folder and DisplayServer.get_name() != "headless":
		root.get_texture().get_image().save_png(folder + "/" + label + ".png")
	for b in root.find_children("*", "Label", true, false):
		if b.is_visible_in_tree() and ("매나루" in b.text or "Maenaru" in b.text or "흰뫼" in b.text or "Huinmoe" in b.text):
			print("  ", b.text.substr(0, 96))

func march(step: int) -> void:
	var pointer: InputEventMouse
	if step == 0:
		pointer = InputEventMouseMotion.new()
	else:
		var click := InputEventMouseButton.new()
		click.button_index = MOUSE_BUTTON_RIGHT
		click.pressed = step == 1
		pointer = click
	# Maenaru on the map of the Five Places 4 save, with the default camera.
	pointer.position = Vector2(424, 187)
	root.push_input(pointer, true)
	print(frame, " march ", pointer.position, " ", step)

func press(code: Key, down: bool, shift := false) -> void:
	var key := InputEventKey.new()
	key.keycode = code
	key.physical_keycode = code
	key.shift_pressed = shift
	key.pressed = down
	Input.parse_input_event(key)
	print(frame, " ", "Shift+" if shift else "", OS.get_keycode_string(code), " ", down)

func defer_prompt() -> bool:
	for label in root.find_children("*", "Label", true, false):
		if label.is_visible_in_tree() and label.text in ["답하는 동안 시간이 멈춘다", "Time is paused while you answer"]:
			tap(KEY_ESCAPE)
			return true
	for b in root.find_children("*", "Button", true, false):
		if not b.is_visible_in_tree():
			continue
		if b.text.begins_with("이 달을 보낸다") or b.text.begins_with("Spend the month") or b.text in ["나중에 선택", "Decide later"]:
			tap(KEY_ESCAPE)
			return true
		if b.text in ["계속", "Continue"]:
			for sibling in b.get_parent().get_children():
				if sibling is Button and sibling.text in ["도감에서 보기", "Read in codex"]:
					tap(KEY_ENTER)
					return true
	return false

func _process(delta: float) -> bool:
	if stage == Stage.END:
		return super._process(delta)
	frame += 1
	if (gate < 0 and frame > 525) or visible_control("EncounterPrompt"):
		snap("blocked")
		finish("road blocked", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"):
		return false
	if started < 0:
		started = frame
	var age := frame - started
	if street_only and gate < 0:
		if age < 10 or defer_prompt():
			return false
		gate = frame
	if gate < 0:
		match age:
			9: defer_prompt()
			14: tap(KEY_TAB)
			18, 19, 20: march(age - 18)
			26: snap("order")
			28: tap(KEY_4)
		if age < 32:
			return false
		if visible_control("WardHome"):
			gate = frame
		elif age % 5 == 0:
			if defer_prompt():
				story_at = frame
			elif story_at >= 0:
				tap(KEY_4)
				story_at = -1
		return false
	match frame - gate:
		6: snap("gate")
		9:
			if not street_only and "--guard-save" in args:
				tap(KEY_F5)
		16: tap(KEY_ENTER)
	if entry < 0:
		if visible_control("TownHeader"):
			entry = frame
			print(frame, " in town")
		elif frame > gate + 36:
			snap("blocked")
			finish("town blocked", 1)
		return false
	if accompany:
		follow_lantern(frame - entry)
		return false
	match frame - entry:
		8: snap("town")
		20: press(KEY_W, true)
		34: press(KEY_W, false)
		40: snap("walk")
		48: finish("home", 1)
	return false

func follow_lantern(t: int) -> void:
	if inn >= 0:
		match frame - inn:
			10: snap("inn")
			20: tap(KEY_ESCAPE)
			30:
				if visible_control("TownHeader"):
					finish("still in town", 1)
				else:
					tap(KEY_F5)
			39: tap(KEY_Z)
			51: snap("book")
			56: finish("lantern home", 1)
		return
	if t == 36 or (turn and t >= 92 and not resumed and "Shift+E" in last_name):
		resumed = t > 36
		press(KEY_SHIFT, true)
		press(KEY_E, true, true)
		press(KEY_E, false, true)
		press(KEY_SHIFT, false)
	if turn and t in [46, 53]:
		press(KEY_S, t == 46)
	if t in [30, 45, 75, 90, 135, 210] or t % 90 == 0:
		snap("lantern" + str(t))
	var action := visible_control("TownAction")
	if action and action.get_child_count() > 1 and action.get_child(1) is Label:
		var words := (action.get_child(1) as Label).text.strip_edges()
		if words != last_name:
			print(frame, " near ", words)
			last_name = words
		if t > (84 if turn else 36) and words in ["주막", "Inn", "Tavern"]:
			inn = frame
			return
	if t >= (420 if turn else 360):
		finish("inn not reached", 1)
