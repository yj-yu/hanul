extends "house_capture.gd"
## Input-only follow-up to the homecoming, at 12 fps. Start on a paused map
## with --campaign --load=quick --speed=0 and a copy of Hearth 3 or 4, or the
## guard route's ledger. A shortfall or payday save also works as a start.
## --wage-short-stop stops after the last paid wage. --wage-earn takes
## boat work before payday. --wage-tavern takes the inn shift instead.
## Add --wage-earned-stop to pause on the earnings,
## or continue to whichever outcome follows. --wage-street adds a greeting
## and --wage-neighbour for the orchard worker after that on the levy route.
## --wage-short-save, --wage-earned-save, --wage-save each press F5 in the
## current profile. Use separate profiles to preserve distinct checkpoints.
## After the parting choose --wage-fruit to carry the delivery and meet the
## carer, or --wage-solo to wait for the former companion to go alone.
## --wage-road-save saves in transit, --wage-fruit-save on confirmed arrival.
## --wage-news waits for word after delivery, up to fourteen campaign days.
## It can begin on a HearthFruitDone save. --wage-news-save saves the report.

const MAP_CARDS := ["HearthNews", "HearthNewsWait", "HearthFruitDone", "HearthFruitRoad", "HearthPaid", "HearthWage",
	"HearthEarned", "HearthShort", "HearthWork", "HearthLedger"]
const WAIT_CARDS := {
	"HearthWork": "HearthWorkWait", "HearthShort": "HearthPayWait",
	"HearthWage": "HearthPayWait", "HearthEarned": "HearthEarning",
	"HearthFruitDone": "HearthFruitRoad", "HearthNews": "HearthNewsWait",
}

var card := ""
var waiting_for := ""
var dispatch_at := -1
var resume_at := -1
var road_at := -1
var road_saved := false
var meet_carer := false
var blocked_at := -1

func _initialize() -> void:
	# Reuse the homecoming input controls and its story deferral rules.
	stage = Stage.WAIT
	change_scene_to_file("res://scenes/Main.tscn")

func _process(delta: float) -> bool:
	if stage == Stage.END:
		return super._process(delta)
	frame += 1
	if frame > (5400 if "--wage-news" in args else 2000):
		finish("wage capture timeout", 1)
		return false
	if started < 0:
		if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"):
			if frame > 200:
				finish("campaign did not open", 1)
			return false
		started = frame
	if stage == Stage.STREET or stage == Stage.NEIGHBOUR:
		greet()
		return false
	if stage == Stage.READ:
		if frame - started >= 6:
			if visible_control("TownHeader") and not visible_control("TownAction"):
				complete(last_name, 90)
			else:
				finish("street prompt did not close", 12)
		return false
	if visible_control("EncounterPrompt"):
		finish("encounter needs a decision", 12)
		return false
	if reading_story():
		started += 1
		if visible_at >= 0:
			visible_at += 1
		return false
	if visible_control("HearthFruitLost"):
		finish("fruit delivery failed", 60)
		return false
	if waiting_for != "":
		wait_for_card()
		return false
	if card != "" and not visible_control(card):
		check_blocker()
		started += 1
		if visible_at >= 0:
			visible_at += 1
		return false
	if card == "":
		for candidate in MAP_CARDS:
			if visible_control(candidate):
				card = candidate
				break
		if card == "":
			check_blocker()
			return false
		if card == "HearthFruitRoad":
			waiting_for = "HearthFruitDone"
			next(Stage.WAIT)
			return false
		if card == "HearthNewsWait":
			if "--wage-news" not in args:
				finish("resume news with --wage-news", 1)
				return false
			waiting_for = "HearthNews"
			next(Stage.WAIT)
			return false
	blocked_at = -1
	show_card()
	return false

func show_card() -> void:
	var save_flag := ""
	match card:
		"HearthShort":
			save_flag = "--wage-short-save"
		"HearthWage", "HearthPaid":
			save_flag = "--wage-save"
		"HearthEarned":
			save_flag = "--wage-earned-save"
		"HearthFruitDone":
			save_flag = "--wage-fruit-save"
		"HearthNews":
			save_flag = "--wage-news-save"
	if not checkpoint(card, save_flag):
		return
	if frame == visible_at + 12:
		read_labels()
	var delay := 48
	var target := "EnterHearthStreet"
	var destination := ""
	match card:
		"HearthWork", "HearthLedger":
			if visible_control("WaitHearthWork"):
				target = "WaitHearthWork"
				destination = "HearthWork"
			else:
				target = "WaitHearthWage"
				destination = "HearthShort"
		"HearthShort":
			delay = 66
			if "--wage-short-stop" not in args and ("--wage-earn" in args or "--wage-tavern" in args):
				target = "TavernHearthWage" if "--wage-tavern" in args else "EarnHearthWage"
				destination = "HearthEarned"
			elif "--wage-short-stop" not in args:
				target = "WaitHearthWage"
				destination = "HearthWage"
		"HearthWage", "HearthPaid":
			delay = 86
			if "--wage-fruit" in args or "--wage-solo" in args:
				target = "CarryHearthFruit" if "--wage-fruit" in args else "WatchHearthFruit"
				destination = "HearthFruitDone"
		"HearthFruitDone":
			delay = 90
			meet_carer = true
			if "--wage-news" in args:
				target = "WaitHearthNews"
				destination = "HearthNews"
		"HearthNews":
			delay = 96
		"HearthEarned":
			delay = 70
			if "--wage-earned-stop" not in args:
				target = "WaitHearthWage"
				destination = "HearthWage"
	var step := frame - visible_at - delay
	if step not in [0, 1, 2]:
		return
	if card == "HearthNews":
		complete(card, 12)
	elif destination == "" and "--wage-news" in args:
		finish("news needs a completed delivery", 12)
	elif destination == "" and "--wage-street" not in args and "--wage-neighbour" not in args:
		complete(card, 12)
	elif not pointer_step(target, step):
		finish(target + " unavailable", 10)
	elif step == 2:
		if destination == "":
			next(Stage.STREET)
		else:
			waiting_for = destination
			next(Stage.WAIT)
			dispatch_at = -1
			resume_at = -1
			blocked_at = -1
		card = ""

# Record what was visible before F5 or a choice. A warning is a prompt to
# inspect the frame, as font metrics can differ on the software renderer.
func read_labels() -> void:
	var panel := visible_control(card)
	if not panel:
		return
	for item in panel.find_children("*", "Label", true, false):
		var label := item as Label
		if not label.is_visible_in_tree() or label.text.is_empty():
			continue
		print(frame, " ", card, " text ", label.text.replace("\n", " | "))
		if label.get_line_count() > label.get_visible_line_count():
			print(frame, " check text height ", label.size)
		if label.autowrap_mode == TextServer.AUTOWRAP_OFF:
			var font := label.get_theme_font("font")
			var size := label.get_theme_font_size("font_size")
			if font.get_string_size(label.text, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x > label.size.x:
				print(frame, " check text width ", label.size)
	for item in panel.find_children("*", "Button", true, false):
		var button := item as Button
		if button.is_visible_in_tree() and not button.text.is_empty():
			print(frame, " action ", button.name, " ", button.text)

func wait_for_card() -> void:
	# The actual amount brought home decides whether the company can pay.
	if waiting_for == "HearthWage" and visible_control("HearthPaid"):
		waiting_for = "HearthPaid"
	if visible_control(waiting_for):
		if waiting_for == "HearthFruitDone" and "--wage-road-save" in args and not road_saved:
			finish("delivery ended before the road save", 12)
			return
		card = waiting_for
		waiting_for = ""
		next(Stage.WAIT)
		return
	# Number 4 also selects a political answer in a court event. Do not send
	# it unless the corresponding map wait panel is visibly in front.
	if not visible_control(WAIT_CARDS[waiting_for]):
		check_blocker()
		return
	blocked_at = -1
	if waiting_for == "HearthFruitDone":
		if road_at < 0:
			road_at = frame
			print(frame, " HearthFruitRoad")
		if "--wage-road-save" in args and not road_saved and frame - road_at >= 16 and already_departed():
			tap(KEY_F5)
			road_saved = true
	var long_wait := waiting_for == "HearthNews" and "--wage-news" in args
	if frame - started > (3300 if long_wait else 720):
		finish(waiting_for + " not reached", 10)
		return
	# Give a declaration or other automatic stop time to be read. Speed 4
	# resumes the map. No order is issued in response to a dispatch.
	if visible_control("AutomaticPause"):
		if dispatch_at < 0:
			dispatch_at = frame
			print(frame, " dispatch")
		if frame - dispatch_at < 52:
			return
		dispatch_at = -1
		in_motion = false
	else:
		dispatch_at = -1
	if frame - started >= 8 and (not in_motion or frame >= resume_at):
		tap(KEY_4)
		in_motion = true
		resume_at = frame + 150

# Solo travel starts at dawn. Until then the same panel is only a countdown
# to the companion's departure, and reloading would resume at the offer.
func already_departed() -> bool:
	if "--wage-solo" not in args:
		return true
	for item in visible_control("HearthFruitRoad").find_children("*", "Label", true, false):
		var label := item as Label
		if label.is_visible_in_tree() and ("홀로 과일" in label.text or "carries the fruit" in label.text):
			return true
	return false

func check_blocker() -> void:
	if blocked_at < 0:
		blocked_at = frame
	var elapsed := frame - blocked_at
	if elapsed in [6, 22, 52]:
		for item in root.find_children("*", "Label", true, false):
			var label := item as Label
			if label.is_visible_in_tree() and ("Esc 미루기" in label.text or "Esc to put off" in label.text):
				print(frame, " pending court decision ", label.text)
				finish("court event left unanswered", 40)
				return
			if elapsed == 22 and label.is_visible_in_tree() and ("Q/Esc 돌아가기" in label.text or "Q/Esc go back" in label.text):
				print(frame, " monthly report, no agenda changes")
				tap(KEY_ESCAPE)
				in_motion = false
				return
		if elapsed == 52:
			for item in root.find_children("*", "Button", true, false):
				var button := item as Button
				if button.is_visible_in_tree() and button.text in ["생각해 본다", "Think it over"]:
					for sibling in button.get_parent().get_children():
						if sibling is Button and sibling.visible and sibling.text in ["2. 외면한다", "2. Turn away"]:
							print(frame, " companion story deferred")
							tap(KEY_ESCAPE)
							in_motion = false
							return
	if elapsed >= 100:
		print(frame, " blocked while waiting for ", waiting_for)
		for item in root.find_children("*", "Button", true, false):
			var button := item as Button
			if button.is_visible_in_tree() and not button.text.is_empty():
				print(frame, " visible action ", button.text)
		finish("unexpected overlay; no option selected", 10)

func greet() -> void:
	var elapsed := frame - started
	if stage == Stage.NEIGHBOUR and elapsed <= 82:
		if elapsed == 82:
			tap(KEY_ESCAPE)
		return
	if elapsed > 440:
		finish("speaker not reached", 10)
		return
	var action := visible_control("TownAction")
	if not action or action.get_child_count() < 2 or not action.get_child(1) is Label:
		approach_at = -1
		return
	var caption: String = action.get_child(1).text
	if caption != last_name:
		print(frame, " near ", caption)
		last_name = caption
	var who := caption.replace(" ", "").to_lower()
	var matched := "흰별새벽" in who or "huinbyeolsaebyeok" in who
	if meet_carer:
		# The old Maenaru carer from Hearth 4, not the first passer-by.
		matched = "매마루늘" in who or "maemaruneul" in who
	elif stage == Stage.NEIGHBOUR:
		matched = "구름가람결" in who or "gureumgaramgyeol" in who
	if not matched:
		approach_at = -1
		return
	if approach_at < 0:
		approach_at = frame
	if frame - approach_at < 14:
		return
	tap(KEY_E)
	if stage == Stage.STREET and "--wage-neighbour" in args and not meet_carer:
		approach_at = -1
		next(Stage.NEIGHBOUR)
	else:
		next(Stage.READ)

func complete(message: String, hold: int) -> void:
	print(frame, " wage capture complete ", message)
	finish(message, hold)
