extends "maenaru_capture.gd"

## kept-first.hsav contains a wounded soldier on the approach. Tend them first.
## --ward-lead orders an envelopment and keeps the camera with the general.
var lead := "--ward-lead" in OS.get_cmdline_user_args()
var joined := -1
func _process(_delta: float) -> bool:
	frame += 1
	if frame == finish + 1:
		unload_current_scene()
	if frame >= finish + 13:
		return true
	if current_scene == null:
		return false
	if last_scene != current_scene.scene_file_path:
		last_scene = current_scene.scene_file_path
		print(frame, " ", last_scene)
		if last_scene.ends_with("/Battle.tscn"):
			fought = true
			joined = frame
			finish = joined + (760 if lead else 465)
		elif fought and last_scene.ends_with("/Campaign.tscn"):
			returned = frame
			finish = frame + 130
	if frame%60==0:
		print("frame ",frame)
	if not fought:
		if frame == (16 if lead else 64):
			tap(KEY_1)
		if frame == (36 if lead else 124):
			tap(KEY_ENTER)
		if frame == (57 if lead else 142):
			tap(KEY_3)
		if frame in [43,97,153,190]:
			for label in root.find_children("*","Label",true,false):
				if label.is_visible_in_tree() and ("아군" in label.text or "적군" in label.text or "흰뫼" in label.text):
					print(frame, " ", label.text)
		if frame == (95 if lead else 214):
			tap(KEY_ENTER)
		if frame>258:
			print("no battle")
			return true
	elif returned<0:
		var n := frame-joined
		if lead:
			match n:
				12: tap(KEY_F3)
				18: tap(KEY_O)
				28,37: tap(KEY_F8)
				47: key(KEY_D,true)
				84: tap(KEY_Q)
				113: tap(KEY_R)
				128:
					key(KEY_D,false)
					key(KEY_SPACE,true)
				161: tap(KEY_E)
				182: tap(KEY_MINUS)
				223: tap(KEY_Q)
				249: tap(KEY_F1)
				268: tap(KEY_BRACKETRIGHT)
				307: tap(KEY_R)
				351: tap(KEY_BRACKETLEFT)
				370: tap(KEY_HOME)
				399: tap(KEY_F8)
				418: tap(KEY_MINUS)
				480: tap(KEY_E)
				520: tap(KEY_F8)
				549: tap(KEY_Q)
				570: tap(KEY_HOME)
				634: key(KEY_SPACE,false)
				654: tap(KEY_TAB)
				675,693: tap(KEY_MINUS)
				720: tap(KEY_ENTER)
		else:
			for at in [54,112,220,303,407,510,635]:
				pointer_step("SelectedSquadCamera", n-at)
			match n:
				8: tap(KEY_O)
				18: tap(KEY_TAB)
				24,29,34,41: tap(KEY_MINUS)
				46: tap(KEY_1)
				83: tap(KEY_O)
				105: tap(KEY_2)
				119: tap(KEY_F8)
				126: tap(KEY_F8)
				170: tap(KEY_BRACKETRIGHT)
				202: tap(KEY_3)
				230: tap(KEY_EQUAL)
				266: tap(KEY_BRACKETRIGHT)
				296: tap(KEY_1)
				322: tap(KEY_MINUS)
				367: tap(KEY_BRACKETRIGHT)
				391: tap(KEY_4)
				431: tap(KEY_F8)
				465: tap(KEY_MINUS)
	if joined>=0 and (frame-joined) in [68,141,220,270,323,418,490,580,650]:
		root.get_texture().get_image().save_png(OS.get_environment("HEARING_OUTPUT")+"/field"+str(frame-joined)+".png")
	return false
