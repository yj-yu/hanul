extends SceneTree
## UI-only campaign recording, 12 fps. Use a copy of Passwatch save 4.
## --campaign --load=quick --speed=0 --house-intro visits the companion first.
## Add --house-visit, or use it alone for a take beginning on the map.
## --house-levy calls the levy instead of volunteering for guard duty.
## --house-gate / --house-home / --house-lit resume from the corresponding paused scene.
## --house-street enters Baramjae to speak with the companion after supper.
## Add --house-neighbour on the levy route to hear the returning neighbour next.
## --house-ledger waits for the next day's ledger instead of entering town.
## --house-ledger-save uses F5 when that ledger opens.
## --house-work resumes at the ledger to wait for work. Add --house-work-save
## to save before --house-street, or --house-ledger to include the previous night.
## --house-save, --house-gate-save, --house-home-save and --house-lit-save
## use F5 in the active profile. Use a separate recording profile for each take.

enum Stage { STREET, NEIGHBOUR, READ, OFFER, ROAD, GATE, GUARD, HOME, SUPPER, LIT, WAIT, LEDGER, WORK_WAIT, WORK, END }

var args := OS.get_cmdline_user_args()
var stage := Stage.STREET if "--house-intro" in args else Stage.OFFER
var frame := 0
var started := -1
var visible_at := -1
var in_motion := false
var last_name := ""
var after_supper := false
var approach_at := -1
var stop_at := 0
var story_at := -1
var story_button: Button

func _initialize() -> void:
	if "--house-gate" in args:
		stage = Stage.GATE
	elif "--house-home" in args:
		stage = Stage.HOME
	elif "--house-work" in args and "--house-ledger" not in args:
		stage = Stage.LEDGER
	elif "--house-lit" in args:
		stage = Stage.LIT
	change_scene_to_file("res://scenes/Main.tscn")

func _process(_delta: float) -> bool:
	frame += 1
	if stage == Stage.END:
		if frame == stop_at:
			unload_current_scene()
		return frame >= stop_at + 12
	if frame > 1800:
		finish("capture timeout", 1)
		return false
	if started < 0:
		if current_scene == null or not current_scene.scene_file_path.ends_with("/Campaign.tscn"):
			if frame > 200:
				finish("campaign did not open", 1)
			return false
		next(stage)
	if stage >= Stage.OFFER:
		if visible_control("EncounterPrompt"):
			finish("encounter")
			return false
		if reading_story():
			# Do not skip an upcoming save or button press while a story covers the map.
			started += 1
			if visible_at >= 0:
				visible_at += 1
			return false
	var elapsed := frame - started
	match stage:
		Stage.STREET, Stage.NEIGHBOUR:
			if stage == Stage.NEIGHBOUR and elapsed <= 65:
				if elapsed == 65:
					tap(KEY_ESCAPE)
				return false
			if stage == Stage.STREET and elapsed in [16, 17, 18]:
				if after_supper:
					if not pointer_step("EnterHearthStreet", elapsed - 16):
						finish("street unavailable")
				elif elapsed == 18:
					tap(KEY_ENTER)
			if elapsed > (420 if after_supper else 300):
				finish("no returning neighbour" if stage == Stage.NEIGHBOUR else "no greeting target")
				return false
			var action := visible_control("TownAction")
			if action and action.get_child_count() > 1 and action.get_child(1) is Label:
				var caption: String = action.get_child(1).text
				if caption != last_name:
					print(frame, " near ", caption)
					last_name = caption
				if stage == Stage.NEIGHBOUR:
					# Folk names have a trade prefix. English may join or split the family name.
					var name_text := caption.replace(" ", "").to_lower()
					if "구름가람결" in name_text or "gureumgaramgyeol" in name_text:
						if approach_at < 0:
							approach_at = frame
						if frame - approach_at >= 16:
							tap(KEY_E)
							finish("Baramjae neighbour", 84)
				elif caption in ["흰별새벽", "Huin Byeolsaebyeok"]:
					if after_supper:
						# Let the caller reach the hero. Only press E while she still has the prompt.
						if approach_at < 0:
							approach_at = frame
						if frame - approach_at < 16:
							return false
						tap(KEY_E)
						if "--house-neighbour" in args:
							approach_at = -1
							next(Stage.NEIGHBOUR)
						else:
							finish("Baramjae greeting", 84)
					else:
						tap(KEY_E)
						next(Stage.READ)
		Stage.READ:
			if elapsed == 70:
				tap(KEY_ESCAPE)
			if elapsed == 78:
				if visible_control("TownHeader"):
					tap(KEY_ESCAPE)
				next(Stage.OFFER)
		Stage.OFFER:
			if checkpoint("HearthOffer"):
				if "--house-visit" in args:
					select_action("VisitHearth", Stage.ROAD)
				else:
					finish("reading offer")
		Stage.ROAD:
			travel("HearthRoad", "HearthGate", Stage.GATE)
		Stage.GATE:
			if checkpoint("HearthGate", "--house-gate-save"):
				select_action("LevyHearth" if "--house-levy" in args else "GuardHearth", Stage.GUARD)
		Stage.GUARD:
			travel("HearthGuard", "HearthHome", Stage.HOME)
		Stage.HOME:
			if checkpoint("HearthHome", "--house-home-save"):
				select_action("CookHearth", Stage.SUPPER)
		Stage.SUPPER:
			travel("HearthSupper", "HearthLit", Stage.LIT)
		Stage.LIT, Stage.WORK:
			var evening := "HearthLedger" if visible_control("HearthLedger") else "HearthLit"
			if stage == Stage.WORK or visible_control("HearthWork"):
				evening = "HearthWork"
			var save_flag := "--house-work-save" if evening == "HearthWork" else "--house-lit-save"
			if checkpoint(evening, save_flag) and frame - visible_at >= 25:
				if evening == "HearthLit" and "--house-ledger" in args:
					select_action("WaitHearthLedger", Stage.WAIT)
				elif "--house-street" in args:
					after_supper = true
					last_name = ""
					next(Stage.STREET)
				elif evening == "HearthWork":
					finish("work complete", 75 - (frame - visible_at))
				else:
					finish("supper complete")
		Stage.WAIT:
			travel("HearthWait", "HearthLedger", Stage.LEDGER)
		Stage.LEDGER:
			if checkpoint("HearthLedger", "--house-ledger-save") and frame - visible_at >= 18:
				if "--house-work" in args:
					select_action("WaitHearthWork", Stage.WORK_WAIT)
				else:
					finish("ledger complete", 75 - (frame - visible_at))
		Stage.WORK_WAIT:
			travel("HearthWorkWait", "HearthWork", Stage.WORK)
	return false

func checkpoint(panel: String, save_flag := "") -> bool:
	if visible_at < 0:
		if not visible_control(panel) or visible_control("TownHeader"):
			if frame - started > 80:
				finish(panel + " unavailable", 10)
			return false
		visible_at = frame
		print(frame, " ", panel)
	if save_flag != "" and save_flag in args and frame == visible_at + 18:
		tap(KEY_F5)
	return true

func select_action(target: String, destination: Stage) -> void:
	var step := frame - visible_at - 48
	if step in [0, 1, 2]:
		if not pointer_step(target, step):
			finish(target + " unavailable")
		elif step == 2:
			next(destination)

func travel(panel: String, destination: String, arrival: Stage) -> void:
	if visible_control(destination):
		next(arrival)
		return
	if visible_at < 0 and visible_control(panel):
		print(frame, " ", panel)
		visible_at = frame
	var elapsed := frame - started
	if stage == Stage.ROAD and elapsed == 6 and "--house-save" in args:
		tap(KEY_F5)
	if not in_motion and elapsed >= 8:
		in_motion = true
		tap(KEY_4)
	# The declaration over Baramjae also stops the clock. Stay on the map
	# to read the dispatch, then resume without issuing any army orders.
	if stage == Stage.WORK_WAIT and elapsed in [155, 250, 345, 440] and visible_control(panel):
		tap(KEY_4)
	if elapsed >= (530 if stage == Stage.WORK_WAIT else 400):
		finish(destination + " not reached", 12)

func next(destination: Stage) -> void:
	stage = destination
	started = frame
	visible_at = -1
	in_motion = false
	print(frame, " ", Stage.keys()[stage])

func finish(reason: String, hold := 60) -> void:
	print(frame, " stop: ", reason)
	stop_at = frame + hold
	stage = Stage.END

func visible_control(target: String) -> Control:
	var item := root.find_child(target, true, false) as Control
	return item if item and item.is_visible_in_tree() else null

# Resume only the unambiguous Continue prompt, never answer a story choice.
func reading_story() -> bool:
	if not is_instance_valid(story_button):
		for button in root.find_children("*", "Button", true, false):
			if button.text not in ["계속", "Continue"]:
				continue
			for sibling in button.get_parent().get_children():
				if sibling is Button and sibling.text in ["도감에서 보기", "Read in codex"]:
					story_button = button
					break
			if story_button:
				break
	if story_button and story_button.get_parent().is_visible_in_tree():
		if not story_button.visible:
			# Defer petitions during these waits and leave the decision to the player.
			if stage in [Stage.WAIT, Stage.WORK_WAIT]:
				for child in story_button.get_parent().get_children():
					if child is Button and child.visible and child.text in ["나중에 선택", "Decide later"]:
						if story_at < 0:
							story_at = frame
							print(frame, " petition")
						elif frame == story_at + 52:
							tap(KEY_ESCAPE)
							story_at = frame
						return true
			finish("story choice")
			return true
		if story_at < 0:
			story_at = frame
			print(frame, " story")
		elif frame == story_at + 24:
			tap(KEY_ENTER)
			story_at = frame
		return true
	if story_at >= 0:
		story_at = -1
		# The destination card pauses the clock itself. Check it before resuming.
		in_motion = false
		return true
	return false

func tap(code: Key) -> void:
	for pressed in [true, false]:
		var event := InputEventKey.new()
		event.keycode = code
		event.physical_keycode = code
		event.pressed = pressed
		Input.parse_input_event(event)
	print(frame, " ", OS.get_keycode_string(code))

func pointer_step(target: String, step: int) -> bool:
	var button := visible_control(target) as Button
	if not button or button.disabled:
		return false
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
	return true
