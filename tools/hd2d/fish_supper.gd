extends "guest_grain.gd"

## Input only, using a disposable quick slot. Run from the salter arrival with
## --campaign --load=quick --speed=0 --fields, 6 fps or 12 with --fish-twelve.
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 350:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--fish-twelve" in args:
		if t % 2: return false
		t >>= 1
	if t == 5: defer_prompt()
	if "--fish-return" in args:
		# The supper take's F5. Allow the midnight reports, then visit in daylight.
		match t:
			10: snap("gate")
			13: tap(KEY_4)
			21, 26: tap(KEY_ENTER)
			35: tap(KEY_SPACE)
			38: snap("morning")
			42: tap(KEY_E)
			48: snap("entry")
			50: shift_e()
			62: snap("walk")
			78, 80, 82: tap(KEY_PAGEUP)
			96: snap("hearth")
			101: shift_e()
			112: snap("words")
			120: tap(KEY_F5)
			125: finish("morning", 1)
		return false
	match t:
		10: snap("gate")
		13: tap(KEY_M)
		18: snap("gift")
		22: tap(KEY_E)
		28: snap("entry")
		30: shift_e()
		40: snap("walk")
		54: snap("basket")
		59, 61, 63: tap(KEY_PAGEUP)
		67: snap("hearth")
		94:
			if "--fish-click" in args: grain_hit(Vector2(335, 150))
			else: shift_e()
		98 when "--fish-click" in args: tap(KEY_SPACE)
		100 when "--fish-click" in args: tap(KEY_F5)
		105 when "--fish-click" in args: shift_e()
		97: snap("wait")
		116: snap("supper")
		141: tap(KEY_F5)
		125: shift_e()
		136: snap("words")
		146: finish("supper",1)
	return false
