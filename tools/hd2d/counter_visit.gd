extends "guest_grain.gd"

## Use an isolated user profile. This sends gameplay input and writes F5.
## 1280x720 / --fixed-fps 12 / -- --campaign --speed=0 --lang=ko
## --hero=core:culture/cheonwon --seed=7 starts in the training yard's town.
## --load=quick --shift takes the same merchant from a night shift into morning.
var merchant := "--shift" in args
var stride := 1 if "--six" in args else 2

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 380 * stride:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	if (frame - started) % stride: return false
	var t := int((frame - started) / stride)
	match t:
		10:
			if merchant: tap(KEY_V)
			else: grain_hit(Vector2(74, 334))
		18: snap("gate")
		22: tap(KEY_E)
		34: snap("town")
		39: grain_hit(Vector2(444, 59) if merchant else Vector2(414, 111))
		49: snap("walk")
	if merchant:
		match t:
			81: snap("stall")
			108: snap("arrived")
			113: shift_e()
			145: snap("room")
			161: tap(KEY_E)
			174: snap("approach")
			201: snap("attend")
			207: tap(KEY_ENTER)
			215: snap("blocked")
			222: tap(KEY_ESCAPE)
			228: tap(KEY_4)
			238: tap(KEY_SPACE)
			245: snap("day")
			251: tap(KEY_E)
			259: snap("offer")
			269: tap(KEY_1)
			271: snap("give")
			279: snap("stock")
			284: tap(KEY_2)
			286: snap("parcel")
			293: snap("accept")
			300: tap(KEY_ESCAPE)
			306: snap("back")
			310: tap(KEY_E)
			317: snap("return")
			322: tap(KEY_ESCAPE)
			326: tap(KEY_F5)
			330: tap(KEY_ESCAPE)
			340: snap("outside")
			344: finish("market", 1)
	else:
		match t:
			75: snap("step")
			100: snap("room")
			106: tap(KEY_E)
			113: snap("approach")
			132: snap("greeting")
			144: snap("attend")
			150: tap(KEY_ENTER)
			159: snap("choose")
			167: tap(KEY_ENTER)
			176: snap("accept")
			184: tap(KEY_ESCAPE)
			190: snap("back")
			195: tap(KEY_E)
			203: snap("return")
			211: tap(KEY_E)
			217: snap("resume")
			220: tap(KEY_F5)
			225: tap(KEY_ESCAPE)
			233: snap("outside")
			236: finish("lesson", 1)
	return false
