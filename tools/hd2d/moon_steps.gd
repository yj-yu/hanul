extends "inn_tale.gd"

## Isolated v37 F5 from Dolgol after the march. --fixed-fps 6, --speed=0.
## Default chooses the shrine. --bird-altar takes the other bird, --bird-free releases both.
## --bird-look only checks an existing trail. Other modes save via F5 after leaving.
var at_steps := -1
var teahouse := -1
var tea := -1
var look := "--bird-look" in args

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 330:
		snap("blocked")
		finish("no approach", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	if frame - started == 15: tap(KEY_V)
	if at_steps < 0:
		if visible_control("FieldHeader"): at_steps = frame
		else: return false
	var t := frame - at_steps
	if t == 11: snap("trail")
	if t == 14: shift_e()
	if t == 25: snap("walk")
	if look:
		if t == 50: snap("follow")
		if t == 54: finish("trail", 1)
		return false
	if teahouse < 0 and visible_control("FieldAction"):
		for line in visible_control("FieldAction").find_children("*", "Label", true, false):
			if line.is_visible_in_tree() and ("은자와" in line.text or "the hermit" in line.text):
				teahouse = frame
	if teahouse < 0: return false
	match frame-teahouse:
		5: snap("cell")
		9: tap(KEY_E)
	if tea < 0 and frame > teahouse + 10 and not visible_control("SiteActions"):
		tea = frame
	if tea < 0: return false
	var span := frame - tea
	if "--bird-film" in args:
		if span == 48: snap("wings")
		if span >= 28 and span < 58: return false
		if span >= 58: span -= 30
	match span:
		4: snap("tea")
		25: snap("birds")
		28:
			if "--bird-free" in args: tap(KEY_ESCAPE)
			elif "--bird-click" in args:
				# Default camera and 640 by 360 logical viewport on the Dolgol arrival.
				for down in [true, false]:
					var pick := InputEventMouseButton.new()
					pick.pressed = down
					pick.button_index = MOUSE_BUTTON_LEFT
					pick.position = Vector2(407, 231)
					root.push_input(pick, true)
				print(frame, " click at 407,231")
			else: tap(KEY_2 if "--bird-altar" in args else KEY_1)
		43: snap("choice")
		60: snap("path")
		64: tap(KEY_ESCAPE)
		71:
			if visible_control("FieldHeader"):
				finish("still in field", 1)
			else:
				tap(KEY_F5)
		79: tap(KEY_Z)
		88: snap("book")
		92: finish("birds", 1)
	return false
