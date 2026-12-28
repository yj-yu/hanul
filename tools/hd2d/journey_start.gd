extends "guest_grain.gd"

## Fresh, isolated profile. 1280x720, --fixed-fps 12 (or 6 with --six).
## The title creates its normal campaign seed. F5 replaces this profile's quick save.
var journey_step := 1 if "--six" in args else 2
## --seat chooses the last lord, looks around, then starts at that lord's seat.
var follow_seat := "--seat" in args
var scene_t := -1
var location := ""

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 270 * journey_step:
		finish("timeout", 1)
		return false
	if not current_scene: return false
	if location != current_scene.scene_file_path:
		location = current_scene.scene_file_path
		print(frame, " location ", location)
		scene_t = frame
	if (frame - scene_t) % journey_step != 0: return false
	var t := int((frame - scene_t) / journey_step)
	if location.ends_with("Title.tscn"):
		match t:
			8: snap("intro")
			12: tap(KEY_ENTER)
			24: snap("title")
			37: tap(KEY_ENTER)
			47: snap("select")
			51:
				if follow_seat: tap(KEY_DOWN)
				else: tap(KEY_ENTER)
			53:
				if follow_seat: tap(KEY_DOWN)
			56:
				if follow_seat: tap(KEY_LEFT)
			66:
				if follow_seat: snap("seat")
			72:
				if follow_seat: tap(KEY_ENTER)
	elif location.ends_with("HeroSetup.tscn"):
		match t:
			10: snap("hero")
			15: tap(KEY_RIGHT)
			24: snap("second")
			29: tap(KEY_LEFT)
			34: snap("again")
			39:
				if not follow_seat: grain_hit(Vector2(216, 53))
			46: snap("clicked")
			50: tap(KEY_TAB)
			57: snap("world")
			61: tap(KEY_DOWN)
			69: snap("person")
			74: tap(KEY_TAB)
			81: snap("home")
			88: tap(KEY_ENTER)
	elif location.ends_with("Campaign.tscn"):
		match t:
			12: snap("prologue")
			16: grain_hit(Vector2(74,334))
			31: snap("spawn")
			37: tap(KEY_E)
			62: snap("town")
			65: tap(KEY_F5)
			71: finish("end", 1)
	return false
