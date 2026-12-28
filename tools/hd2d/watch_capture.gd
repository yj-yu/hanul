extends "wage_capture.gd"

## Record a watch through visible controls only. Use a disposable copy of
## LWWedB.hsav as quick.hsav. At 12 fps, append to --campaign --load=quick
## --speed=0 --lang=ko (or en). No flags just reads the current card.
## From the offer, choose --watch-carer, --watch-guest or --watch-trust.
## --watch-auto lets the two households decide at dawn without a click.
## From a saved leg, omit the choice. Pick one destination:
##   --watch-outbound, --watch-together, --watch-returning, --watch-home,
##   --watch-next (see two reunions, starting at or before the first),
##   --watch-next-road (the outbound crossing after the return trip),
##   --watch-break (march away during the first paused crossing),
##   --watch-ashore (follow the march from the Released save to Baramjae).
## --watch-break chooses the carer at the offer unless --watch-guest
## is specified. It also works from the first paused outbound save.
## For example, --watch-break --watch-save records a confirmed departure.
## --watch-ashore uses Esc to set aside the named young challenger, including on reload.
## --watch-save presses F5 once at that card and waits for the toast.
## --watch-street visits the couple or the two courtiers ashore, after F5
## if requested. --watch-quick shortens reading time for smoke checks.
## From a Home, Stranded, Released or Missed save, omit the destination to inspect it.

const CARDS := ["WatchOffer", "WatchOutbound", "WatchTogether", "WatchReturning",
	"WatchHome", "WatchStranded", "WatchMissed", "WatchReleased", "WatchAshore"]
const CHOICES := {
	"--watch-carer": "WatchCarer", "--watch-guest": "WatchGuest",
	"--watch-trust": "WatchTrust", "--watch-auto": "dawn",
}
const GOALS := {
	"--watch-outbound": "WatchOutbound", "--watch-together": "WatchTogether",
	"--watch-returning": "WatchReturning", "--watch-home": "WatchHome",
	"--watch-next": "WatchTogether", "--watch-next-road": "WatchOutbound",
	"--watch-break": "WatchReleased", "--watch-ashore": "WatchAshore",
}

var challenge_at := -1
var choice := ""
var goal := ""
var reunions := 0
var saw_return := false
var fast := false
var saving := -1
var saved := false
var pending := ""
var click_step := 0
var choice_at := -1
var march_at := -1
var confirmed_at := -1
var released_at := -1
var card_text := ""
var first_speaker := ""

func _initialize() -> void:
	super._initialize()
	for arg in args:
		if arg in CHOICES and choice.is_empty():
			choice = CHOICES[arg]
		elif arg in GOALS and goal.is_empty():
			goal = GOALS[arg]
		elif arg.begins_with("--watch-") and arg not in ["--watch-save", "--watch-street", "--watch-quick"]:
			finish("unknown or duplicate watch option " + arg, 1)
			return
	fast = "--watch-quick" in args
	if goal.is_empty() and (not choice.is_empty() or "--watch-street" in args):
		goal = "WatchTogether"
	if "--watch-street" in args and goal not in ["WatchTogether", "WatchAshore"]:
		finish("street requires a reunion or a visit ashore", 1)
	if goal == "WatchAshore" and not choice.is_empty():
		finish("start --watch-ashore from the released save", 1)
	if choice == "WatchTrust" and ("--watch-next" in args or "--watch-next-road" in args):
		finish("a single household cannot start a second visit", 1)
	if goal == "WatchReleased" and choice in ["WatchTrust", "dawn"]:
		finish("the hero must volunteer before marching away", 1)

func _process(delta: float) -> bool:
	if stage == Stage.END:
		return super._process(delta)
	frame += 1
	if frame > 1800:
		finish("watch capture timeout", 1)
		return false
	if started < 0:
		if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"):
			if frame > 200:
				finish("campaign did not open", 1)
			return false
		started = frame
	if saving >= 0 and not saved:
		check_save()
		return false
	# On this march the challenger can arrive at midnight. Esc defers
	# just this encounter without submitting an answer to the simulation.
	if goal == "WatchAshore" and not saved and (challenge_at < 0 or frame <= challenge_at + 52) and not visible_control("MapCommands"):
		for label in root.find_children("*", "Label", true, false):
			if label.is_visible_in_tree() and label.text in ["겁 없는 소년", "A fearless boy"]:
				if challenge_at < 0:
					challenge_at = frame
					print(frame, " defer ", label.text)
				elif frame == challenge_at + 44:
					tap(KEY_ESCAPE)
				return false
	if released_at >= 0 and challenge_at >= 0 and frame == challenge_at + 52 and visible_control("MapCommands") and not visible_control("WatchAshore"):
		tap(KEY_3)
		return false
	if visible_control("EncounterPrompt"):
		finish("encounter left unanswered", 12)
		return false
	if stage in [Stage.STREET, Stage.READ]:
		street()
		return false
	if reading_story():
		return false
	var shown := ""
	for candidate in CARDS:
		if visible_control(candidate):
			shown = candidate
			break
	if released_at >= 0 and shown != "WatchAshore" and frame - released_at > 650:
		finish("WatchAshore not reached", 12)
		return false
	if shown.is_empty():
		# The visit card goes away when the visitor reaches Maenaru.
		# The general's column is still on the road in the other direction.
		if released_at >= 0 and visible_control("MapCommands"):
			blocked_at = -1
			var pause_card := visible_control("AutomaticPause")
			if pause_card and dispatch_at < 0:
				dispatch_at = frame
				for line in pause_card.find_children("*", "Label", true, false):
					if line.is_visible_in_tree():
						print(frame, " automatic pause on march ", line.text)
			elif not pause_card:
				dispatch_at = -1
			return false
		check_blocker()
		return false
	blocked_at = -1
	if shown != card:
		if not pending.is_empty() or (card.is_empty() and not choice.is_empty() and shown != "WatchOffer"):
			finish("unexpected watch card " + shown, 12)
			return false
		if goal == "WatchReleased" and shown == goal and confirmed_at < 0:
			finish("watch already released without our confirmation", 12)
			return false
		card = shown
		visible_at = frame
		in_motion = false
		resume_at = -1
		if card == "WatchTogether":
			reunions += 1
		if card == "WatchReturning":
			saw_return = true
		print(frame, " ", card)
	var elapsed := frame - visible_at
	if elapsed == 5:
		read_labels()
	if not pending.is_empty():
		continue_click()
	elif arrived():
		at_goal(elapsed)
	elif goal == "WatchAshore":
		if card != "WatchReleased":
			finish("expected WatchReleased, saw " + card, 12)
		elif released_at < 0 and elapsed >= (10 if fast else 48) and visible_control("MapCommands"):
			released_at = frame
			tap(KEY_3)
	elif card == "WatchOffer":
		at_offer(elapsed)
	elif goal == "WatchReleased":
		leave_watch(elapsed)
	elif card in ["WatchHome", "WatchMissed", "WatchStranded", "WatchReleased", "WatchAshore"]:
		if elapsed >= 6:
			finish("expected " + goal + ", ended at " + card, 48)
	else:
		continue_trip(elapsed)
	return false

func arrived() -> bool:
	if goal.is_empty():
		return true
	if card != goal or ("--watch-next" in args and reunions < 2):
		return false
	return "--watch-next-road" not in args or saw_return

func at_offer(elapsed: int) -> void:
	if goal == "WatchReleased" and choice.is_empty():
		choice = "WatchCarer"
	if choice.is_empty():
		finish("choose a household or --watch-auto", 1)
	elif choice_at >= 0:
		if frame - choice_at > (230 if choice == "dawn" else 30):
			finish("visit did not start", 12)
	elif elapsed >= (10 if fast else 72):
		choice_at = frame
		if choice == "dawn":
			tap(KEY_3)
		else:
			click(choice)

# Never wait or change speed on this branch. The same paused tick must
# reach both the warning and the explicit confirmation of the march.
func leave_watch(elapsed: int) -> void:
	if card != "WatchOutbound":
		finish("cannot release watch from " + card, 12)
	elif confirmed_at >= 0:
		if frame - confirmed_at > 30:
			finish("no WatchReleased after confirmation", 12)
	elif march_at >= 0:
		var warning_time := frame - march_at
		if warning_time == 5:
			read_labels()
		if warning_time >= (10 if fast else 58):
			click("WatchConfirmMarch")
	elif elapsed >= (10 if fast else 54):
		if not visible_control("WatchWait"):
			finish("expected paused first crossing", 12)
		else:
			click("WatchMarch")

func continue_trip(elapsed: int) -> void:
	var delay := 10 if fast else (72 if card == "WatchTogether" else 28)
	if elapsed < delay:
		return
	# Only use the named wait button on a paused leg. On a running leg,
	# advance at level three once, leaving enough frames to see the road.
	var wait := visible_control("WatchWait") as Button
	if wait and not wait.disabled:
		if frame >= resume_at:
			click("WatchWait")
	elif not in_motion and not visible_control("AutomaticPause"):
		tap(KEY_3)
		in_motion = true

func click(target: String) -> void:
	pending = target
	click_step = 0
	continue_click()

func continue_click() -> void:
	if not pointer_step(pending, click_step):
		finish(pending + " unavailable", 12)
		return
	click_step += 1
	if click_step < 3:
		return
	if pending == "WatchWait":
		in_motion = false
		resume_at = frame + 16
	elif pending == "WatchMarch":
		march_at = frame
	elif pending == "WatchConfirmMarch":
		confirmed_at = frame
	elif pending == "WatchStreet":
		next(Stage.STREET)
	pending = ""

func at_goal(elapsed: int) -> void:
	if elapsed < 6:
		return
	if "--watch-save" in args and not saved:
		saving = frame
		tap(KEY_F5)
		return
	if "--watch-street" not in args:
		if saved or elapsed >= (10 if fast else 74):
			done(card, 8)
		return
	if elapsed < (12 if fast else 66):
		return
	# Only greet people whose names were visible on this card.
	for item in visible_control(card).find_children("*", "Label", true, false):
		if item.is_visible_in_tree():
			card_text += " " + item.text
	click("WatchStreet")

func check_save() -> void:
	for item in root.find_children("*", "Label", true, false):
		if item.is_visible_in_tree() and item.text in ["빠르게 저장했다, F9로 불러오기", "Quick saved, F9 to load"]:
			print(frame, " F5 confirmed ", card)
			saved = true
			return
	if frame - saving >= 20:
		finish("no quick-save confirmation", 10)

func street() -> void:
	var elapsed := frame - started
	if stage == Stage.READ:
		if elapsed == 5 and (not visible_control("TownHeader") or visible_control("TownAction")):
			finish("conversation did not open", 12)
		elif elapsed >= (12 if fast else 84):
			if not first_speaker.is_empty():
				done(first_speaker + " / " + last_name, 10)
			else:
				first_speaker = last_name
				approach_at = -1
				tap(KEY_ESCAPE)
				next(Stage.STREET)
		return
	if elapsed > 180:
		finish("no matching street prompt", 12)
		return
	if first_speaker.is_empty() and elapsed in [7, 13] and visible_control("TownHeader"):
		tap(KEY_PAGEUP)
	if elapsed < (24 if first_speaker.is_empty() else 5):
		return
	var prompt := visible_control("TownAction")
	if not prompt or prompt.get_child_count() < 2 or not prompt.get_child(1) is Label:
		approach_at = -1
		return
	var caption: String = prompt.get_child(1).text.strip_edges()
	if caption != last_name:
		last_name = caption
		approach_at = -1
		print(frame, " near ", caption)
	if caption.is_empty() or caption == first_speaker or not card_text.contains(caption):
		return
	if approach_at < 0:
		approach_at = frame
	if frame - approach_at >= (4 if fast else 14):
		tap(KEY_E)
		next(Stage.READ)

func done(result: String, hold: int) -> void:
	print(frame, " watch capture complete ", result)
	finish(result, hold)
