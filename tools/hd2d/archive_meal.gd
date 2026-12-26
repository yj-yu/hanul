extends "guest_grain.gd"

## Disposable Dawn quick slot, speed 0, 6 fps. --meal-kitchen leaves
## the rice at the pot. --meal-cancel walks away. --meal-watch waits at
## the archive and leaves any saga decision for the player.
## --meal-drag uses the pointer. --meal-resume starts from a paid tally.
var bell := -1

func paper_drag(t: int) -> void:
	var m: InputEventMouse
	if t == 36 or t == 58:
		m = InputEventMouseButton.new()
		m.button_index = MOUSE_BUTTON_LEFT
		m.pressed = t == 36
	else:
		m = InputEventMouseMotion.new()
		m.button_mask = MOUSE_BUTTON_MASK_LEFT
	m.position = Vector2(365,170) + Vector2(-86,17) * minf(1.0, (t-36) / 20.0)
	root.push_input(m,true)

func archive_open() -> bool:
	for b in root.find_children("*","Button",true,false):
		if b.is_visible_in_tree() and ("두 기록을 장터" in b.text or "Read both records" in b.text):
			return true
	for l in root.find_children("*","Label",true,false):
		if l.is_visible_in_tree() and l.text in ["지워진 족보","The Scraped Genealogy"]:
			return true
	return false

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 490:
		finish("timeout",1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--meal-page" in args and t >= 33:
		match t:
			36: tap(KEY_E)
			44: snap("reopened")
			51: finish("opened" if archive_open() else "missing", 1)
		return false
	if "--meal-resume" in args and t >= 34: t += 60
	if "--meal-kitchen" in args and t >= 94:
		if t < 123:
			match t:
				95: tap(KEY_E)
				107: snap("echo")
			return false
		t -= 29
	if "--meal-drag" in args and t >= 36 and t <= 58:
		paper_drag(t)
		if t == 47: snap("half")
		return false
	match t:
		5: defer_prompt()
		9: tap(KEY_V)
		15: snap("gate")
		18: grain_key()
		32: snap("paper")
		36,38,40,42,44,46,48,50,52,54: tap(KEY_LEFT)
		47: snap("half")
		56,58: tap(KEY_DOWN)
		62: snap("stamp")
		70: snap("both")
		74: tap(KEY_2 if "--meal-kitchen" in args else KEY_1)
		79: snap("choice")
		83: tap(KEY_ESCAPE if "--meal-cancel" in args else KEY_E)
		91: snap("meal")
	if "--meal-watch" in args or "--meal-resume" in args:
		if bell >= 0:
			match frame - bell:
				7: snap("genealogy")
				17: tap(KEY_ESCAPE)
				22: snap("ledger")
				26: tap(KEY_F5)
				32: finish("genealogy",1)
			return false
		if t > 103 and t % 5 == 0:
			if archive_open():
				bell = frame
				return false
			if defer_prompt(): print("DEFER ", t)
		match t:
			98: tap(KEY_E)
			103: tap(KEY_4)
			120: snap("night")
			156: snap("next")
			201: snap("last")
			236: snap("bell")
			395: tap(KEY_F5)
			402: finish("no card",1)
		return false
	match t:
		95:
			if not "--meal-cancel" in args: tap(KEY_ESCAPE)
		101: tap(KEY_ESCAPE)
		106: tap(KEY_F5)
		111: tap(KEY_Z)
		117: snap("history")
		120: finish("meal",1)
	return false
