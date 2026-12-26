extends "guest_grain.gd"

# Input-only run from a copy of the Nakunseong square save, 1280×720, ko.
# --stall-twelve for fixed-fps 12. --stall-short uses the separate Taegyeong
# shortage fixture (fixed-fps 6 unless --stall-twelve was also specified).
func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 500:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	var t := frame - started
	if "--stall-twelve" in args:
		if t % 2: return false
		t >>= 1
	match t:
		12: tap(KEY_V)
		20: snap("gate")
		25: tap(KEY_E)
		33: snap("inside")
	if "--stall-short" in args:
		match t:
			36: grain_hit(Vector2(416, 40))
			47: tap(KEY_7)
			56: tap(KEY_1)
			105: snap("approach")
			153: snap("stall")
			166: snap("line")
			175: tap(KEY_E)
			178: snap("exchange")
			182: snap("receipt")
			190: snap("updated")
			202: snap("moved")
			206: tap(KEY_F5)
			213: finish("market relief", 1)
		return false
	match t:
		43: grain_hit(Vector2(392, 58))
		54: snap("walk")
		64: snap("approach")
		91: snap("stall")
		99: grain_hit(Vector2(255, 238))
		102: snap("exchange")
		105: snap("receipt")
		112: snap("updated")
		118: grain_hit(Vector2(253, 250))
		132: snap("walkhall")
		160: snap("hall")
		166: tap(KEY_F5)
		171: finish("market hall", 1)
	return false
