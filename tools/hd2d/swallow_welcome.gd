extends "guest_grain.gd"

## Disposable CottageRide.hsav or TowerRide.hsav, --speed=0 --fixed-fps 6.
## --welcome-revisit opens an already settled save without waiting or writing.
## --welcome-pointer clicks the flying bird and the mobile in a live welcome.
## --welcome-controls clicks the return and news buttons in a still or missed visit.
var welcome_revisit := "--welcome-revisit" in args
var arrival_frame := -1
var clock_status: Label
var saw_ride := false

# Point at the actual field, including its focus transform.
func field_hit(point: Vector2) -> void:
	var field := root.find_child("FieldHeader", true, false).get_parent() as Control
	grain_hit(field.get_global_transform_with_canvas() * point)

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 290:
		snap("blocked")
		finish("welcome timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	match t:
		5: defer_prompt()
		9: tap(KEY_V)
		19: grain_key()
		48: tap(KEY_E)
		58: snap("cot")
		67: tap(KEY_UP)
	if welcome_revisit:
		match t:
			70: snap("revisit")
			78: snap("settled")
			80:
				if "--welcome-controls" in args: field_hit(Vector2(246, 214))
				else: finish("revisit", 1)
			85: snap("hearth")
			89: field_hit(Vector2(161, 215))
			95: snap("reopened")
			97: finish("controls", 1)
		return false

	# The simulation's per-frame budget varies. Time the walk from the
	# actual clock stop, not a guessed number of frames at speed four.
	match t:
		76:
			snap("departure")
			for label in root.find_children("*", "Label", true, false):
				if label.is_visible_in_tree() and label.text in ["잠시 멈춤", "Paused"]:
					clock_status = label
					break
		85: tap(KEY_E)
		90: tap(KEY_4)
		96: snap("road")
	if arrival_frame < 0:
		if t < 86: return false
		if not is_instance_valid(clock_status):
			finish("missing clock", 1)
			return false
		if clock_status.text not in ["잠시 멈춤", "Paused"]:
			saw_ride = true
			return false
		if not saw_ride: return false
		arrival_frame = frame
	match frame - arrival_frame:
		0: snap("arrival")
		5: snap("welcome")
		10: snap("meeting")
		15: snap("together")
		21: snap("escort")
		30: snap("settled")
		32: tap(KEY_F5)
		39:
			if "--welcome-controls" in args: field_hit(Vector2(246, 214))
			elif "--welcome-pointer" in args:
				field_hit(Vector2(330, 65) if "--swallow-tower" in args else Vector2(344, 116))
			else: tap(KEY_E)
		43: snap("returning")
		52: snap("hearth")
		55:
			if "--welcome-controls" in args: field_hit(Vector2(161, 215))
			elif "--welcome-pointer" in args: field_hit(Vector2(411, 128))
			else: tap(KEY_UP)
		58: snap("revisit")
		66: snap("reopened")
		68: finish("welcome", 1)
	return false
