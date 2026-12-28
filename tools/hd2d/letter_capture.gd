extends "wage_capture.gd"
## Input-only letter recording. Run the campaign at 12 fps with --load=quick
## --speed=0 in a separate profile copied from Fates 2 (or 1).
## Choose --letter-private or --letter-petition, or resume a save using
## --letter-road, --letter-answer or --letter-decision. No mode just reads the first card.
## --letter-accept or --letter-return answers an available public grant.
## --letter-slow and --letter-medium use speed 2 or 3 for short trips. Default is 4.
## --letter-march clicks MarchLetter before answering the grant in Maenaru.
## Use --letter-march-save for a save on the way, --letter-arrival-save after.
## When resuming from the road, use --letter-answer-save for the next card.
## --letter-midnight waits for the map clock to roll over before accepting.
## --letter-street follows the former carer in Maenaru for an E greeting.
## --letter-oath starts on the paused map just before the sworn bond,
## advances at speed 3 and visits the carer when the oath card appears.
## Pick at most one F5 point per profile: --letter-road-save (optionally
## --letter-road-stop), --letter-answer-save or --letter-decision-save.

const LETTER_CARDS := ["LetterOffer", "LetterRoad", "LetterAnswer", "LetterDecision", "LetterOath"]
const SAVE_POINTS := ["--letter-road-save", "--letter-answer-save", "--letter-decision-save",
	"--letter-march-save", "--letter-arrival-save"]
var save_point := ""
var marching := false
var clock_label: Label
var overnight_start := -1
var previous_hour := -1
var oath_time := ""
var waited := false
var pending_click := ""
var click_step := 0
var sent_save := false
var read_at := -1
var resumed_at := -1
var observe_only := false

func _process(delta: float) -> bool:
	if stage == Stage.END:
		return super._process(delta)
	frame += 1
	if frame > 5000:
		finish("letter capture timeout", 1)
		return false
	if started < 0:
		if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"):
			if frame > 200:
				finish("campaign did not open", 1)
			return false
		started = frame
		if not valid_options():
			finish("incompatible letter capture options", 1)
			return false
	if stage == Stage.STREET:
		# Use the player's camera keys so the two tables can be seen at street level.
		if frame - started in [7, 13]:
			tap(KEY_PAGEUP)
		if frame - started < 24:
			return false
		greet()
		return false
	if stage == Stage.READ:
		if frame - started >= 6:
			if visible_control("TownHeader") and not visible_control("TownAction"):
				complete(last_name, 90)
			else:
				finish("street conversation did not open", 12)
		return false
	if visible_control("EncounterPrompt"):
		finish("encounter needs a decision", 12)
		return false
	if reading_story():
		started += 1
		if visible_at >= 0:
			visible_at += 1
		return false
	if waiting_for == "LetterOath" and not visible_control("LetterOath"):
		check_blocker()
		if stage != Stage.END and frame - started == 16:
			tap(KEY_3)
		return false
	# Follow the named panel actually shown. Never infer an outcome from a choice.
	var shown := ""
	for candidate in LETTER_CARDS:
		if visible_control(candidate):
			shown = candidate
			break
	if shown.is_empty():
		check_blocker()
		return false
	blocked_at = -1
	if shown != card:
		if not waiting_for.is_empty() and waiting_for != shown:
			finish("expected " + waiting_for + ", saw " + shown, 12)
			return false
		if card == "LetterRoad" and save_point == road_save_option() and not sent_save:
			finish("road ended before requested F5", 12)
			return false
		card = shown
		waiting_for = ""
		visible_at = frame
		resumed_at = -1
		in_motion = false
		read_at = -1
		dispatch_at = -1
		print(frame, " ", card)
	var elapsed := frame - visible_at
	if elapsed == 8:
		read_labels()
		read_at = frame
	if observe_only:
		if elapsed >= 84:
			complete(card, 12)
	elif not pending_click.is_empty():
		click_next()
	elif not waiting_for.is_empty():
		if frame - started > 90:
			finish("no transition to " + waiting_for, 12)
	elif card == "LetterRoad":
		follow_letter(elapsed)
	else:
		read_letter(elapsed)
	return false

func valid_options() -> bool:
	for choices in [["--letter-private", "--letter-petition", "--letter-road", "--letter-answer", "--letter-decision", "--letter-oath"],
			["--letter-accept", "--letter-return"], ["--letter-slow", "--letter-medium"]]:
		var selected := 0
		for flag in choices:
			if flag in args:
				selected += 1
		if selected > 1:
			return false
	for flag in SAVE_POINTS:
		if flag in args:
			if not save_point.is_empty():
				return false
			save_point = flag
	if "--letter-private" in args or "--letter-petition" in args:
		waiting_for = "LetterOffer"
	elif "--letter-road" in args:
		waiting_for = "LetterRoad"
	elif "--letter-answer" in args:
		waiting_for = "LetterAnswer"
	elif "--letter-decision" in args:
		waiting_for = "LetterDecision"
	elif "--letter-oath" in args:
		waiting_for = "LetterOath"
	else:
		observe_only = true
		for arg in args:
			if arg.begins_with("--letter-"):
				return false
	return true

func click(target: String, destination := "") -> void:
	pending_click = target
	click_step = 0
	waiting_for = destination
	click_next()

func click_next() -> void:
	if not pointer_step(pending_click, click_step):
		finish(pending_click + " unavailable", 12)
		return
	click_step += 1
	if click_step < 3:
		return
	if pending_click == "LetterStreet":
		meet_carer = true
		next(Stage.STREET)
	elif pending_click == "ContinueLetter":
		resumed_at = frame
	else:
		if pending_click == "MarchLetter":
			marching = true
		started = frame
	pending_click = ""

func save_if_requested(option: String) -> void:
	if not sent_save and save_point == option:
		tap(KEY_F5)
		sent_save = true

func map_clock() -> Label:
	for item in root.find_children("*", "Label", true, false):
		var label := item as Label
		var line := label.text
		if label.is_visible_in_tree() and line.length() == 5 and line[2] == ":" and line.left(2).is_valid_int() and line.right(2).is_valid_int():
			return label
	return null

func read_letter(elapsed: int) -> void:
	if card == "LetterOath" and elapsed in [8, 90]:
		var clock := map_clock()
		if not clock or (elapsed == 90 and clock.text != oath_time):
			finish("clock advanced while reading oath", 12)
			return
		oath_time = clock.text
		print(frame, " oath clock ", oath_time)
	if elapsed == 18:
		if card == "LetterAnswer":
			save_if_requested("--letter-arrival-save" if marching else "--letter-answer-save")
		elif card == "LetterDecision":
			save_if_requested("--letter-decision-save")
	if "--letter-midnight" in args and not waited and card == "LetterAnswer" and visible_control("AcceptLetterGrant") and elapsed >= 68:
		wait_for_midnight()
		return
	if elapsed < (72 if card == "LetterOffer" else 96):
		return
	if card == "LetterOffer":
		if "--letter-private" in args:
			click("SealPrivate", "LetterRoad")
		elif "--letter-petition" in args:
			click("SealPetition", "LetterRoad")
		else:
			complete(card, 12)
	elif card == "LetterAnswer" and "--letter-march" in args and not marching:
		click("MarchLetter", "LetterRoad")
	elif card == "LetterAnswer" and "--letter-accept" in args:
		click("AcceptLetterGrant", "LetterDecision")
	elif card == "LetterAnswer" and "--letter-return" in args:
		click("ReturnLetterGrant", "LetterDecision")
	elif "--letter-street" in args or "--letter-oath" in args:
		click("LetterStreet")
	else:
		complete(card, 12)

# The same warrant may buy a different meal tomorrow. Read the visible HH:MM
# clock; do not depend on a particular tick rate, garrison size or answer.
func wait_for_midnight() -> void:
	if overnight_start < 0:
		clock_label = map_clock()
		if not clock_label:
			finish("map clock unavailable", 12)
			return
		previous_hour = clock_label.text.left(2).to_int()
		overnight_start = frame
		print(frame, " wait overnight ", clock_label.text)
		tap(KEY_3)
		return
	if frame - overnight_start > 300 or not is_instance_valid(clock_label):
		finish("no change of day", 12)
		return
	var hour := clock_label.text.left(2).to_int()
	if hour < previous_hour:
		print(frame, " day changed ", clock_label.text)
		if not visible_control("AutomaticPause"):
			tap(KEY_SPACE)
		waited = true
		visible_at = frame
	else:
		previous_hour = hour

func road_save_option() -> String:
	return "--letter-march-save" if marching else "--letter-road-save"

func follow_letter(elapsed: int) -> void:
	if elapsed >= 4:
		save_if_requested(road_save_option())
	if "--letter-road-stop" in args:
		if elapsed >= 20:
			complete(card, 12)
		return
	if frame - read_at >= 96 and read_at > 0:
		read_labels()
		read_at = frame
	# Let a dispatch remain legible. The simulation resumes only via the
	# visible road panel. A story requiring an answer stops the recording.
	if visible_control("AutomaticPause"):
		if dispatch_at < 0:
			dispatch_at = frame
			print(frame, " dispatch")
		if frame - dispatch_at < 48:
			return
		dispatch_at = -1
		in_motion = false
	else:
		dispatch_at = -1
	if elapsed < 12:
		return
	var resume := visible_control("ContinueLetter") as Button
	if resume and not resume.disabled:
		if resumed_at < 0 or frame - resumed_at > 24:
			click("ContinueLetter")
			in_motion = false
		return
	if not in_motion or frame >= resume_at:
		tap(KEY_2 if "--letter-slow" in args else (KEY_3 if "--letter-medium" in args else KEY_4))
		in_motion = true
		resume_at = frame + 150

func complete(message: String, hold: int) -> void:
	if "--letter-midnight" in args and not waited:
		finish("no overnight wait", 12)
		return
	if not sent_save and not save_point.is_empty():
		finish("requested F5 not reached", 12)
		return
	print(frame, " letter capture complete ", message)
	finish(message, hold)
