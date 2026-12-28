extends "first_day.gd"

## --fixed-fps 6 -- --lang=ko --six, isolated profile. A regular title start.
## Listen to the same visible buttons as the player. Stop before the
## milestone so that no recruits can be lost. F5 replaces only the quick slot.
var reached := -1
var left_desk := -1

func _process(delta: float) -> bool:
	if stage == Stage.END or not location.ends_with("Campaign.tscn") or frame - scene_t < 28 * resident_step:
		return super._process(delta)
	frame += 1
	if (frame - scene_t) % resident_step != 0: return false
	var t := int((frame - scene_t) / resident_step)
	if reached < 0:
		if t == 39: snap("street")
		if t > 235:
			snap("other")
			finish("no office door",1)
			return false
		var caption := current_scene.find_child("TownAction",true,false)
		if caption != null and caption.is_visible_in_tree():
			for line: Label in caption.find_children("*","Label",true,false):
				if line.text in ["관아","Office"]:
					reached = t
					snap("door")
		return false
	if left_desk < 0:
		match t - reached:
			5: tap(KEY_E)
			18: snap("inside")
			21: tap(KEY_E)
			45: snap("talk")
			50:
				for row: Button in current_scene.find_children("*","Button",true,false):
					if row.is_visible_in_tree() and ("수레 호위" in row.text or " guards " in row.text and "Lead " in row.text):
						print(frame, " selected ", row.text)
						grain_hit(row.get_global_rect().get_center())
						left_desk = t
						return false
				finish("no local watch today",1)
		return false
	match t - left_desk:
		9: snap("called")
		30: snap("square")
		34: tap(KEY_E)
		40: snap("stop")
		44: tap(KEY_F5)
		48:
			for down in [true,false]:
				var k := InputEventKey.new()
				k.keycode = KEY_V
				k.physical_keycode = KEY_V
				k.shift_pressed = true
				k.pressed = down
				Input.parse_input_event(k)
		56: snap("guide")
		61: tap(KEY_2)
		72: snap("resume")
		78: finish("ruler resumed",1)
	return false
