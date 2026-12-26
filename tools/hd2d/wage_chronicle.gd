extends "house_capture.gd"

## Run at 12 fps from a paused Coda save using a disposable profile.
## --both toggles between both names and clears the filter.
## --journal-save presses F5 after midnight. --journal-hold leaves time paused.
## With --no-gift, expect no shortcuts on a save before the fruit has arrived.
func _process(delta: float) -> bool:
	if stage == Stage.END:
		return super._process(delta)
	frame += 1
	if started < 0:
		if current_scene == null or not current_scene.scene_file_path.ends_with("/Campaign.tscn"):
			if frame > 300: finish("no campaign",1)
			return false
		started = frame
	var n := frame - started
	if n == 16 and "--journal-hold" not in args: tap(KEY_3)
	if n == 28 and "--journal-hold" not in args: tap(KEY_SPACE)
	if n == 33 and "--journal-save" in args: tap(KEY_F5)
	if n == 39: tap(KEY_Z)
	if n in [59,60,61]:
		if "--no-gift" in args:
			if visible_control("FindFruitCarer") or visible_control("FindFruitSender"):
				finish("unexpected shortcut", 1)
		elif not pointer_step("FindFruitCarer", n - 59):
			finish("missing carer", 1)
	if n in [128,129,130] and "--both" in args:
		pointer_step("FindFruitSender",n-128)
	if n in [158,159,160] and "--both" in args:
		pointer_step("FindFruitSender",n-158)
	if n == 167 and "--both" in args:
		tap(KEY_ESCAPE)
	if n in [83,140,164]:
		for item in root.find_children("*","LineEdit",true,false):
			if item.is_visible_in_tree():
				print(frame, " filter ", item.text)
				if "--no-gift" not in args:
					var expected := "매마루늘"
					if "--both" in args and n >= 140:
						expected = "흰별새벽" if n == 140 else ""
					if "--lang=en" in args and expected != "":
						expected = "Mae Maruneul" if expected == "매마루늘" else "Huin Byeolsaebyeok"
					if item.text != expected:
						finish("unexpected filter", 1)
						return false
		for button in root.find_children("*","Button",true,false):
			if button.is_visible_in_tree() and (String(button.name).begins_with("FindFruit") or button.text in ["지도","Map"]):
				print(frame, " ", button.name, " ",button.text," ",button.get_global_rect()," minimum ",button.get_minimum_size())
		for label in root.find_children("*","Label",true,false):
			if label.is_visible_in_tree() and not label.text.is_empty() and ("매마루늘" in label.text or "Maruneul" in label.text or "흰별새벽" in label.text or "Byeolsaebyeok" in label.text):
				print(frame, " shown ", label.text)
	if n == 175:
		finish("read",12)
	return false
