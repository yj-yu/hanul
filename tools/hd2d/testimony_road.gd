extends "house_capture.gd"
## Start forty ticks before the rival reaches the outlaws, or before the army gets home.
## Pass --ward-return, --ward-onward, or --ward-home. Writes to a disposable F5 slot.
var reported := -1
var answered := -1
var home := false
var folder := OS.get_environment("HEARING_OUTPUT")

func snap(label: String) -> void:
	print(frame," shot ",label)
	if folder:
		root.get_texture().get_image().save_png(folder+"/"+label+".png")

func _process(delta: float) -> bool:
	if stage == Stage.END:
		return super._process(delta)
	frame += 1
	if frame > 515:
		snap("timeout")
		finish("dispatch timed out", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"):
		return false
	if started < 0:
		started = frame
		home = "--ward-home" in args
	var age := frame - started
	if age == 20:
		if home:
			tap(KEY_ESCAPE)
		snap("before")
		for b in root.find_children("*","Button",true,false):
			if not home and b.is_visible_in_tree() and ("치료해 준다" in b.text or "Tend his wounds" in b.text):
				tap(KEY_ESCAPE)
				break
	if age == 32: tap(KEY_3)
	if reported < 0:
		if age in [55,100,153]: snap("wait"+str(age))
		if visible_control("WardHome" if home else "WardDispatch"):
			reported = frame
		return false
	var t := frame - reported
	if t == 22: snap("news")
	var target := "WardWait" if home else ("WardOnward" if "--ward-onward" in args else "WardReturn")
	if t in [86,87,88]:
		if not pointer_step(target, t-86):
			finish("missing "+target, 1)
		if t == 88 and not home: answered = frame
	if home and t == 91: tap(KEY_4)
	if home and answered < 0 and visible_control("WardMuster"): answered = frame
	if answered >= 0:
		match frame-answered:
			25: snap("route")
			48: tap(KEY_F5)
			67: finish("road complete", 7)
	return false
