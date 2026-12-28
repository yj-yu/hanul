extends "house_capture.gd"
## Start paused with a copy of Peace-Tend, Peace-Share or Peace-Keep as the only quicksave.
## --relief=Heard|Serve|Supply|Leave|March|Street|Muster|Ledger|Serving|Kept|Supplied|Local
## --relief-street opens town after the decision. --relief-save uses the profile's F5 slot.
## --relief-ride orders a march to the reported band after the decision.
## --relief-muster advances from a decision to the next actual muster.
var mode := "Heard"
var page := ""
var phase := 0
var stamp := 0
var seen := ""
var folder := OS.get_environment("HEARING_OUTPUT")
var fast := false
var play := -1
var complete := 0

func _initialize() -> void:
	super._initialize()
	for item in args:
		if item.begins_with("--relief="):
			mode = item.get_slice("=", 1)
	fast = "--relief-quick" in args

func shot(note: String) -> void:
	print(frame, " shot ", note)
	if folder:
		root.get_texture().get_image().save_png(folder + "/" + note + ".png")

func move_to(n: int) -> void:
	phase = n
	stamp = frame

func pause_for(n: int) -> int:
	return mini(n, 10) if fast else n

func press_target(target: String, elapsed: int) -> bool:
	if elapsed in [0,1,2]:
		if not pointer_step(target, elapsed):
			finish("unavailable " + target, 1)
	return elapsed == 2

func final_page() -> void:
	if "--relief-save" in args:
		tap(KEY_F5)
	move_to(6)

func _process(delta: float) -> bool:
	if stage == Stage.END:
		return super._process(delta)
	frame += 1
	if frame >= 1400:
		shot("timeout")
		finish("timeout phase " + str(phase), 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"):
		return false
	if started < 0:
		started = frame
		stamp = frame
	var age := frame - stamp
	var current := ""
	for suffix in ["Heard", "Serving", "Supplied", "Kept", "Local", "Broken", "Mustered"]:
		if visible_control("Testimony"+suffix):
			current = suffix
			break
	if current != page:
		page = current
		print(frame," page ",page)
	if age > 0 and age % 150 == 0:
		shot("wait"+str(frame))
	match phase:
		0:
			if age == pause_for(30):
				shot("open")
				if page == "": tap(KEY_3)
				move_to(1)
		1:
			if page != "":
				seen = page
				move_to(2)
		2:
			if age == pause_for(30):
				shot(seen)
			if age < pause_for(74): return false
			if mode == "Street" or mode == "Heard" or mode == seen or mode == "Muster" or mode == "Ledger":
				final_page()
			elif press_target("Testimony"+("Serve" if mode in ["Serve","March","Serving"] else mode), age - pause_for(74)):
				move_to(3)
		3:
			if age == pause_for(29):
				shot("choice")
			if age < pause_for(58): return false
			if mode == "Serve" or mode == "March":
				if press_target("Testimony"+("Time" if mode == "Serve" else "March"), age - pause_for(58)):
					move_to(4)
			else:
				final_page()
		4:
			if mode == "March":
				if age == pause_for(22): shot("warning")
				if press_target("TestimonyMarch", age - pause_for(52)):
					move_to(5)
			elif page == "Kept":
				move_to(5)
		5:
			if age == pause_for(32):
				shot("after")
				final_page()
		6:
			if age < pause_for(45): return false
			if "--relief-ride" in args:
				if press_target("TestimonyMarch", age - pause_for(45)):
					move_to(11)
			elif mode == "Street" or "--relief-street" in args:
				if press_target("TestimonyStreet", age - pause_for(45)):
					move_to(7)
			elif mode == "Muster" or "--relief-muster" in args:
				tap(KEY_4)
				move_to(8)
			elif mode == "Ledger":
				if press_target("TestimonyLedger", age - pause_for(45)):
					move_to(9)
			else:
				shot("end")
				finish("decision " + mode, 8)
		7:
			if visible_control("TownAction") and play < 0:
				play = frame
			if play < 0: return false
			var s := frame-play
			if s in [11,18]: tap(KEY_PAGEUP)
			if s in [32,45,116,129]: tap(KEY_E)
			if s == 102: tap(KEY_ESCAPE)
			if s in [26,79,178]: shot("street"+str(s))
			if s == 192: finish("street", 6)
		8:
			if page == "Mustered":
				shot("muster")
				if "--relief-save" in args: tap(KEY_F5)
				move_to(10)
			elif page != "" and age in [117,194,261,412,629]:
				tap(KEY_4)
		11:
			if age == pause_for(24): shot("warning")
			if press_target("TestimonyMarch", age - pause_for(47)):
				move_to(12)
		12:
			if age == pause_for(32):
				shot("away")
				if "--relief-save" in args: tap(KEY_F5)
				finish("away", 13)
		9,10:
			if age == pause_for(65):
				shot("receipt")
				finish("receipt", 10)
	return false
