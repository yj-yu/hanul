extends "wage_capture.gd"

## Start from the real title screen at 12 fps, without --campaign or --load.
## --letter-slot=1..8 (default 1), --watch-slot=1..8 or --testimony-slot=1..5.
## --testimony-tour hovers over all three meal choices before opening one.
## --testimony-midnight presses 3 and waits for TestimonyHeard.
## Slots 4 and 5 defer the wounded soldier and verify the actual battle or dispatch.
## --letter-back closes and reopens the list. --letter-keys switches with Tab
## and presses the selected number instead of clicking the chapter.
## --letter-resume clicks Resume instead. Supply a slot to check its opening
## screen, or omit it to accept the resumed map or any correspondence card.
## --letter-oath advances slot 8 until the swearers' card opens.
## --letter-save presses F5 once in the active profile. Use a disposable copy.

const SCREENS := ["TestimonyHeard", "LetterOffer", "LetterRoad", "LetterAnswer", "LetterDecision", "LetterOath",
	"WatchOffer", "WatchOutbound", "WatchTogether", "WatchReturning", "WatchHome", "WatchStranded", "WatchMissed", "WatchReleased", "WatchAshore"]
const OPENING := ["", "LetterOffer", "LetterOffer", "LetterRoad", "LetterAnswer", "LetterOffer", "MapCommands", "MapCommands", "MapCommands"]
const WATCH_OPENING := ["", "WatchOffer", "WatchTogether", "WatchTogether", "WatchTogether", "WatchAshore", "MapCommands", "MapCommands", "MapCommands"]
var buttons: Array[String] = []
var slot := 0
var resume := false
var oath := false
var midnight := false
var saved := false
var intro_checked := false
var requested := ""
var book := "Letter"
var book_changes := 0

func _initialize() -> void:
	super._initialize()
	resume = "--letter-resume" in args
	oath = "--letter-oath" in args
	midnight = "--testimony-midnight" in args
	for arg in args:
		if arg.begins_with("--letter-slot=") or arg.begins_with("--watch-slot=") or arg.begins_with("--testimony-slot="):
			book = arg.get_slice("-", 2).capitalize()
			var value := arg.trim_prefix("--" + book.to_lower() + "-slot=")
			var limit := 5 if book == "Testimony" else 8
			if slot != 0 or value.length() != 1 or not value.is_valid_int() or value.to_int() not in range(1, limit + 1):
				finish("expected one --letter-slot=1..8, --watch-slot=1..8 or --testimony-slot=1..5", 1)
				return
			slot = value.to_int()
	if not resume and slot == 0:
		slot = 1
	if midnight and (book != "Testimony" or slot > 3):
		finish("--testimony-midnight requires --testimony-slot=1..3", 1)
		return
	if oath and (slot != 8 or book != "Letter"):
		finish("--letter-oath requires --letter-slot=8", 1)
		return
	requested = "LetterResume" if resume else book + "Start" + str(slot)
	if "--letter-back" in args or "--letter-cancel" in args:
		buttons.append_array(["LetterStories", "LetterBack"])
	buttons.append_array(["LetterStories", requested])

func _process(delta: float) -> bool:
	if stage == Stage.END:
		return super._process(delta)
	frame += 1
	if frame > 650:
		finish("timeout waiting for " + (buttons[0] if buttons else requested), 1)
		return false
	if buttons:
		visit_title()
	elif current_scene and current_scene.scene_file_path.ends_with("/Campaign.tscn"):
		check_start()
	return false

func visit_title() -> void:
	if not current_scene or not current_scene.scene_file_path.ends_with("/Title.tscn"):
		return
	if not intro_checked:
		if visible_control("SkipPrologue"):
			buttons.push_front("SkipPrologue")
		elif not visible_control("LetterStories"):
			return
		intro_checked = true
	var target := buttons[0]
	# Require the list to have actually closed before trying to reopen it.
	if target == "LetterStories" and visible_control("LetterBack"):
		return
	if target == requested and not resume and visible_control("LetterBack") and not visible_control(requested):
		# Tab goes to the next older story. The original book can be two tabs away.
		book_changes += 1
		target = book + "Tab"
		if book_changes > 2 or not visible_control(target):
			finish("missing book for " + requested, 1)
			return
		buttons.push_front(target)
	var button := visible_control(target) as Button
	if visible_at < 0:
		if not button:
			return
		visible_at = frame
	var elapsed := frame - visible_at
	if elapsed == 8 and target == requested:
		var prefix := "WatchStart" if visible_control("WatchStart1") else "LetterStart"
		if visible_control("TestimonyStart1"):
			prefix = "TestimonyStart"
		var count := 4 if prefix == "WatchStart" and not visible_control("WatchStart5") else 8
		if prefix == "TestimonyStart":
			count = 5 if visible_control("TestimonyStart4") else 3
		for i in range(1, count + 1):
			var entry := visible_control(prefix + str(i)) as Button
			if not entry:
				finish("missing story " + str(i), 12)
				return
			print(frame, " ", entry.name, " ", entry.text, " disabled=", entry.disabled, " ", entry.get_global_rect())
	var delay := 6 if target == "SkipPrologue" else (54 if target == requested else 24)
	if target == requested and book == "Testimony" and not resume:
		if "--testimony-tour" in args:
			delay = 139
			if elapsed in [8, 44, 80, 116]:
				var number := slot if elapsed == 116 else 1 + [8, 44, 80].find(elapsed)
				if not pointer_step("TestimonyStart" + str(number), 0):
					finish("missing meal " + str(number), 1)
					return
		elif elapsed == 12 and "--letter-keys" not in args:
			pointer_step(target, 0)
	if elapsed >= delay:
		if "--letter-keys" in args and not resume and target in ["LetterTab", "WatchTab", "TestimonyTab", requested]:
			tap(KEY_TAB if target != requested else KEY_1 + slot - 1)
			buttons.pop_front()
			visible_at = -1
		elif not pointer_step(target, elapsed - delay):
			finish("cannot click " + target, 12)
		elif elapsed == delay + 2:
			buttons.pop_front()
			visible_at = -1

func check_start() -> void:
	if started < 0:
		started = frame
		print(frame, " campaign from ", requested)
	# The overnight story is still pending on the first return. Defer just that
	# prompt, as in the street capture, before checking the pier on the map.
	if book == "Watch" and slot == 5 and frame - started == 22:
		for label in root.find_children("*", "Label", true, false):
			if label.is_visible_in_tree() and label.text in ["겁 없는 소년", "A fearless boy"]:
				tap(KEY_ESCAPE)
				return
	if book == "Testimony" and slot in [4, 5] and not resume:
		check_road()
		return
	var shown := ""
	for panel in SCREENS:
		if visible_control(panel):
			shown = panel
			break
	if shown.is_empty() and visible_control("MapCommands"):
		shown = "MapCommands"
	if frame - started < 12 or shown.is_empty():
		return
	if (oath or midnight) and shown == "MapCommands":
		if not in_motion:
			tap(KEY_3)
			in_motion = true
		return
	var expected: String = OPENING[slot]
	if book == "Testimony":
		expected = "TestimonyHeard" if midnight else "MapCommands"
	elif book == "Watch":
		expected = WATCH_OPENING[slot]
	elif oath:
		expected = "LetterOath"
	if not expected.is_empty() and shown != expected:
		finish("expected " + expected + ", saw " + shown, 12)
		return
	if visible_at < 0:
		card = shown
		visible_at = frame
		print(frame, " ", card)
		read_labels()
	if shown != card:
		finish("screen changed to " + shown, 12)
		return
	if frame - visible_at >= 60:
		if "--letter-save" in args and not saved:
			tap(KEY_F5)
			saved = true
			return
		print(frame, " letter title complete ", requested, " ", card)
		finish(card, 24 if saved else 12)

func check_road() -> void:
	match frame - started:
		22:
			for label in root.find_children("*", "Label", true, false):
				if label.is_visible_in_tree() and label.text in ["버려진 병사", "A soldier left behind"]:
					tap(KEY_ESCAPE)
					return
			finish("missing soldier on the road", 1)
		39:
			tap(KEY_3)
		_:
			if frame - started < 40: return
			var expected := "EncounterPrompt" if slot == 4 else "WardDispatch"
			if not visible_control(expected): return
			if visible_at < 0:
				visible_at = frame
				card = expected
				read_labels()
			if frame - visible_at == 64:
				print(frame, " letter title complete ", requested, " ", expected)
				finish(expected, 8)
