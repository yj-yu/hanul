extends "guest_grain.gd"

## Use a disposable Taegyeong quick slot from the swallow visit, --speed=0
## --fixed-fps 6. Input only. Stop on the local path before committing any march.
## --fork-revisit checks a second branch and a blank map. --fork-march presses E.
## --fork-home follows the perched bird home. --fork-pointer resumes with a click.
## Add --fork-twelve when capturing at --fixed-fps 12.
var fork_double := "--fork-twelve" in args

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > (420 if fork_double else 213):
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if fork_double:
		if t % 2: return false
		t = t >> 1
	if t >= 82 and "--fork-home" in args:
		match t:
			82: tap(KEY_V)
			96: snap("homeward")
			114: snap("homewall")
			132: snap("homelane")
			155: snap("letter")
			160: tap(KEY_E)
			170: snap("watch")
			177: finish("home", 1)
		return false
	match t:
		5: defer_prompt()
		8: snap("start")
		9: root.warp_mouse(Vector2(131,124))
		14: snap("map")
		19: tap(KEY_V)
		21: snap("fork")
		26: snap("wall")
		30: tap(KEY_V)
		34: snap("pause")
		39:
			if "--fork-pointer" in args: grain_hit(Vector2(378,171))
			else: tap(KEY_V)
		47: snap("road")
		59: snap("ridge")
		80: snap("post")
		82:
			if "--fork-march" in args: tap(KEY_E)
			elif "--fork-revisit" in args: tap(KEY_ESCAPE)
			else: finish("fork", 1)
		87:
			snap("after")
			if "--fork-march" in args: finish("march", 1)
		89: root.warp_mouse(Vector2(163,181))
		92: snap("other")
		95: tap(KEY_V)
		100: snap("east")
		115: snap("arrive")
		123: tap(KEY_ESCAPE)
		126: root.warp_mouse(Vector2(59,229))
		128: snap("perch")
		129: tap(KEY_V)
		136: snap("ordinary")
		139: finish("return", 1)
	return false
