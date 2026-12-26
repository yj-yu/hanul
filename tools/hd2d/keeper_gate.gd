extends "guest_grain.gd"

## Disposable quick save from Taegyeong after Dayul gives the address.
## --keeper-start begins one choice earlier at the archive bell.
## --keeper-mouse taps the rings. --keeper-file seals the account.
## --keeper-later leaves the testimony unanswered. --keeper-return
## revisits a settled or unanswered gate from its own quick save.
func strike(right: bool) -> void:
	if "--keeper-mouse" in args:
		grain_hit(Vector2(349 if right else 291, 197))
	else:
		tap(KEY_RIGHT if right else KEY_LEFT)

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 360:
		finish("timeout",1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if t <= 9:
		if t == 5: defer_prompt()
		if t == 9: tap(KEY_V)
		return false
	if "--keeper-start" in args:
		if t < 62:
			match t:
				18: grain_key()
				36: tap(KEY_E)
				42: snap("question")
				48: tap(KEY_2)
				56: snap("address")
				60: tap(KEY_ENTER)
			return false
		t -= 52
	if "--keeper-return" in args:
		match t:
			15: snap("lane")
			19: grain_key()
			44: snap("memory")
			49: tap(KEY_E)
			57: snap("reading")
			64: finish("revisit",1)
		return false
	match t:
		15: snap("lane")
		19: grain_key()
		27: snap("approach")
		39: snap("rings")
		57: snap("call")
		59: strike(true)
		63: snap("miss")
		86: snap("repeat")
		89,104: strike(false)
		94,99: strike(true)
		97: snap("reply")
		113: snap("open")
		118: tap(KEY_E)
		128: snap("testimony")
		133:
			if "--keeper-later" in args: tap(KEY_ESCAPE)
			else: tap(KEY_2 if "--keeper-file" in args else KEY_1)
		143: snap("answer")
		148:
			if not "--keeper-later" in args: tap(KEY_ENTER)
		154: snap("mark")
		158: tap(KEY_F5)
		164: grain_key()
		180: snap("notice")
		185:
			if "--keeper-later" in args or "--keeper-file" in args: finish("keeper",1)
			else: tap(KEY_E)
		193: snap("speaker")
		206: tap(KEY_E)
		214: snap("listener")
		228: finish("keeper",1)
	return false
