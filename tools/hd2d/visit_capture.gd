extends SceneTree
## Full campaign input capture at 12 fps. No state edits or forced movement.
## Use --campaign --maenaru --speed=0, optionally --continue-march for the second battle.
## A mid-march save can be resumed with --campaign --load=quick --speed=0 --recall.
## Use --load=auto --extract-at-pass with the second encounter autosave to try a fighting withdrawal.
## Add --pass-watch to save at the letter, share food and follow the visit through the gate battle.
## Replay from that letter with --load=quick --pass-resume. Add --pass-chase to keep food,
## or --pass-defend to share and turn back at the enemy order.
## --pass-after-save replaces the current quick slot 15 frames into the gate result.
## --pass-exile follows a fallen gate to the displaced household's arrival and invitation.
## --load=quick --pass-arrival starts at the saved fall. Add --pass-friend to talk
## and share a drink before the invitation. Either option implies --pass-exile.
var at_pass := false
var pass_watch := false
var pass_resume := false
var pass_chase := false
var pass_defend := false
var pass_after_save := false
var pass_exile := false
var pass_arrival := false
var pass_town := false
var pass_street := false
var pass_friend := false
var exile_at := -1
var meet_at := -1
var order_at := -1
var clash_at := -1
var result_at := -1
var saga_at := -1
var saga_continue: Button
var fought := false
var back_at := -1
var frame := 0
var finish := 850
var meal_at := -1
var gate_at := -1
var watch_at := -1
var report_at := -1
var last_encounter := -1
var was_pending := false
var first := true
var shelter := true
var talk_at := -1
var caption := ""

func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	pass_resume = "--pass-resume" in args
	pass_chase = "--pass-chase" in args
	pass_defend = "--pass-defend" in args
	pass_after_save = "--pass-after-save" in args
	pass_arrival = "--pass-arrival" in args
	pass_town = "--pass-town" in args
	pass_street = "--pass-street" in args
	pass_friend = "--pass-friend" in args
	pass_exile = ("--pass-exile" in args or pass_arrival or pass_friend) and not pass_chase and not pass_defend
	pass_watch = "--pass-watch" in args or pass_chase or pass_defend or pass_resume or pass_exile
	at_pass = "--extract-at-pass" in args and not pass_resume and not pass_arrival
	first = "--maenaru" in OS.get_cmdline_user_args()
	shelter = (first and not "--continue-march" in OS.get_cmdline_user_args()) or "--recall" in OS.get_cmdline_user_args()
	if first and not shelter:
		finish = 286
	change_scene_to_file("res://scenes/Main.tscn")

func showing(target: String) -> bool:
	var item := root.find_child(target, true, false) as Control
	return item != null and item.is_visible_in_tree()

func _process(_delta: float) -> bool:
	frame += 1
	if frame == finish + 1:
		unload_current_scene()
	if frame >= finish + 13:
		return true
	if frame > finish or current_scene == null:
		return false
	if pass_town:
		if frame == 22:
			tap(KEY_ENTER)
		capture_pass_greeting()
		return false
	if at_pass and not return_from_pass():
		return false
	if pass_watch:
		capture_pass()
		return false
	if not first and shelter:
		pointer_step("RecallToHall", frame - 42)
		if frame == 47:
			tap(KEY_3)
	if first and meal_at < 0:
		match frame:
			14,23: tap(KEY_DOWN)
			35: tap(KEY_ENTER)
			53,72: tap(KEY_A)
		if showing("KitchenShare"):
			meal_at = frame
			print("meal at ", frame)
	if meal_at >= 0:
		pointer_step("KitchenShare", frame - meal_at - 36)
		pointer_step("ReturnToHall" if shelter else "ContinueMarch", frame - meal_at - 81)
		if not shelter and frame == meal_at + 85:
			tap(KEY_4)
	if gate_at < 0 and showing("KitchenGate"):
		gate_at = frame
		print("gate at ", frame)
		if first and not shelter:
			tap(KEY_SPACE)
	if gate_at >= 0 and not shelter and watch_at < 0:
		pointer_step("VisitReminder", frame - gate_at - 32)
		if frame == gate_at + 37:
			tap(KEY_4 if at_pass else KEY_3)
	if not shelter and meal_at >= 0 and frame == meal_at + 93:
		tap(KEY_F5)
	var pending := showing("EncounterPrompt")
	if not at_pass and (meal_at >= 0 or not first) and pending and not was_pending:
		last_encounter = frame
		print("next battle at ", frame)
	was_pending = pending
	if last_encounter >= 0:
		if pending and frame - last_encounter in [11,23]:
			tap(KEY_A)
		if not first and not pending and frame == last_encounter + 60 and watch_at == -1:
			tap(KEY_3)
		if not pending and frame == last_encounter + 80:
			tap(KEY_F5)
	if frame == 460 and report_at < 0 and not at_pass:
		tap(KEY_F5)
		finish = 490
	if watch_at < 0 and showing("KitchenWatch"):
		watch_at = frame
		print("watch at ", frame)
	if watch_at >= 0:
		pointer_step("VisitReminder", frame - watch_at - 32)
		if not at_pass and frame == watch_at + 35 and showing("KitchenWatch"):
			tap(KEY_2)
	if report_at < 0 and showing("KitchenReport"):
		report_at = frame
		print("report at ", frame)
		finish = frame + 360
	if report_at >= 0:
		if frame == report_at + 47:
			tap(KEY_ENTER)
		var action := root.find_child("TownAction", true, false) as Control
		if action and action.is_visible_in_tree() and talk_at < 0:
			var label: String = action.get_child(1).text
			if label != caption:
				print("E target ", frame, ": ", label)
				caption = label
			if label in ["매마루늘", "흰누리누리"]:
				talk_at = frame + 9
				finish = talk_at + 75
		if frame == talk_at:
			tap(KEY_E)
	if frame % 90 == 0:
		print("frame ",frame)
	return false

func return_from_pass() -> bool:
	if current_scene.scene_file_path.ends_with("/Battle.tscn"):
		fought = true
	elif fought and back_at < 0 and current_scene.scene_file_path.ends_with("/Campaign.tscn"):
		back_at = frame
		print("returned at ", frame)
	if back_at < 0:
		pointer_step("SelectedSquadCamera", frame - 126)
		match frame:
			11: tap(KEY_G)
			23: tap(KEY_DOWN)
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
			288: tap(KEY_ENTER)
		return false
	if pass_watch:
		return true
	pointer_step("KitchenKeep", frame - back_at - 43)
	if frame == back_at + 66:
		tap(KEY_1)
	return frame > back_at + 66

func capture_pass() -> void:
	if pass_arrival:
		# Loading after the fall restores the journey, not the one-time result card.
		if current_scene.scene_file_path.ends_with("/Campaign.tscn") and not reading_saga():
			capture_exile()
		return
	if back_at < 0:
		if not showing("KitchenShare"):
			return
		back_at = frame
		print("letter resumed at ", frame)
	var elapsed := frame - back_at
	if elapsed == 15 and not pass_resume:
		tap(KEY_F5)
	pointer_step("KitchenKeep" if pass_chase else "KitchenShare", elapsed - 40)
	pointer_step("WaitForPassOrder", elapsed - 80)
	if order_at < 0 and showing("PassOrder"):
		order_at = frame
		print("pass order at ", frame)
	pointer_step("DefendPass" if pass_defend else "VisitReminder", elapsed - 130)
	if elapsed == 137:
		tap(KEY_4)
	if elapsed > 137 and (result_at < 0 or pass_exile) and last_encounter < 0 and reading_saga():
		return
	if clash_at < 0 and showing("PassClash"):
		clash_at = frame
		print("gate clash at ", frame)
	if result_at < 0 and showing("PassResult"):
		result_at = frame
		print("pass result at ", frame)
		if pass_exile:
			finish = frame + 480
	if pass_after_save and not pass_chase and not pass_defend and result_at >= 0 and frame == result_at + 15:
		tap(KEY_F5)
	if pass_exile and result_at >= 0:
		capture_exile()
		return
	if pass_defend:
		if last_encounter < 0 and elapsed > 130 and showing("EncounterPrompt"):
			last_encounter = frame
			print("rematch at ", frame)
			finish = frame + 72
		return
	if watch_at < 0 and showing("KitchenWatch"):
		watch_at = frame
		print("watch at ", frame)
	if watch_at >= 0:
		pointer_step("VisitReminder", frame - watch_at - 32)
		if frame == watch_at + 35 and showing("KitchenWatch"):
			tap(KEY_4)
	if report_at < 0 and showing("KitchenReport"):
		report_at = frame
		print("report at ", frame)
	if report_at >= 0 and frame == report_at + 30:
		tap(KEY_4)
	# Pursuit can end before the family visit. Keep both outcomes in the recording.
	if report_at >= 0 and result_at >= 0 and frame == maxi(report_at + 30, result_at):
		finish = frame + 60

func capture_exile() -> void:
	if exile_at < 0 and showing("PassExile"):
		exile_at = frame
		print("exile at ", frame)
	if meet_at < 0 and showing("MeetPassExile"):
		meet_at = frame
		print("arrival at ", frame)
		finish = frame + (215 if pass_friend else 45 + 2 + 60) + (166 if pass_street else 0)
	if meet_at >= 0:
		var elapsed := frame - meet_at
		if pass_friend:
			pointer_step("ChatPassExile", elapsed - 43)
			pointer_step("DrinkPassExile", elapsed - 96)
			if elapsed in [47, 100]:
				tap(KEY_4)
		if pass_street:
			var after := elapsed - (150 if pass_friend else 45)
			if after == 36:
				tap(KEY_F5)
			if after == 57:
				tap(KEY_ENTER)
			if after > 57:
				capture_pass_greeting()
		# A disabled invitation is an outcome too. Keep the cost on screen.
		pointer_step("InvitePassExile", elapsed - (150 if pass_friend else 45))
	elif exile_at >= 0:
		pointer_step("WaitPassExile", frame - exile_at - 48)
		if frame == exile_at + 53:
			tap(KEY_4)

func capture_pass_greeting() -> void:
	var button := root.find_child("TownAction", true, false) as Control
	if button and button.is_visible_in_tree() and talk_at < 0:
		var label: String = button.get_child(1).text
		if label != caption:
			print("E target ", frame, ": ", label)
			caption = label
		if label in ["흰별새벽", "Huin Byeolsaebyeok"]:
			tap(KEY_E)
			talk_at = frame
			finish = frame + 72
	if pass_town and frame == 250 and talk_at < 0:
		finish = frame + 12

# The day change may queue several story cards. Only read those with a visible
# Continue button, never enter a choice or dismiss the player's next encounter.
func reading_saga() -> bool:
	if showing("EncounterPrompt"):
		return false
	if not is_instance_valid(saga_continue):
		for button in root.find_children("*", "Button", true, false):
			if button.text not in ["계속", "Continue"]:
				continue
			for sibling in button.get_parent().get_children():
				if sibling is Button and sibling.text in ["도감에서 보기", "Read in codex"]:
					saga_continue = button
					break
			if saga_continue != null:
				break
	if saga_continue != null and saga_continue.get_parent().is_visible_in_tree():
		if not saga_continue.visible:
			return true # A story choice is pending. Number keys would pick an answer.
		if saga_at < 0:
			saga_at = frame
			print("story at ", frame)
		elif frame == saga_at + 22:
			tap(KEY_ENTER)
			saga_at = frame
		return true
	if saga_at >= 0:
		saga_at = -1
		tap(KEY_4)
	return false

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
