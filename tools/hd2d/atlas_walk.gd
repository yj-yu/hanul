extends "guest_grain.gd"

## Replay real inputs in an isolated 1280x720 profile. F5 writes quick.hsav.
## --fixed-fps 12 (or 6 with --six) -- --campaign --speed=0 --lang=ko
## --hero=core:culture/cheonwon --seed=7 or --load=quick --fields --student
## with the Bukgwan lesson started in counter_visit.gd.
var atlas_step := 1 if "--six" in args else 2
var student := "--student" in args
# The expanded time label sits to the left of the 3D town at the current zoom.
# Warp uses window pixels. push_input below uses the logical 640 × 360 canvas.
const TRAVEL_TIME := Vector2(125, 175)

func zoom_at(point: Vector2) -> void:
	for down in [true, false]:
		var wheel := InputEventMouseButton.new()
		wheel.position = point
		wheel.button_index = MOUSE_BUTTON_WHEEL_UP
		wheel.pressed = down
		root.push_input(wheel, true)

func _process(delta: float) -> bool:
	if stage == Stage.END: return super._process(delta)
	frame += 1
	if frame > 310 * atlas_step:
		finish("timeout", 1)
		return false
	if not current_scene or not current_scene.scene_file_path.ends_with("/Campaign.tscn"): return false
	if started < 0: started = frame
	if (frame - started) % atlas_step != 0: return false
	var t := int((frame - started) / atlas_step)
	match t:
		10:
			if not student: grain_hit(Vector2(74, 334))
		18: snap("first")
		20: Input.warp_mouse(Vector2(824, 524))
		25: tap(KEY_ESCAPE)
		32: snap("atlas")
		39: Input.warp_mouse(Vector2(362, 328))
		46: snap("hover")
		53:
			if not student: zoom_at(Vector2(181, 162))
		60: snap("zoom")
		63:
			if not student: Input.warp_mouse(TRAVEL_TIME * 2)
		68: snap("label")
		73: grain_hit(Vector2(181, 164) if student else TRAVEL_TIME)
		82: snap("walk")
		103: snap("half")
		124: snap("post")
		130: tap(KEY_E)
		139: snap("decision")
	if student:
		match t:
			146: tap(KEY_ESCAPE)
			150: tap(KEY_V)
			169: snap("back")
			192: snap("street")
			209: snap("lesson")
			215: snap("master")
			226: tap(KEY_F5)
			231: finish("returned", 1)
	else:
		match t:
			142: tap(KEY_3)
			151: snap("road")
			166: snap("arrived")
			173: tap(KEY_E)
			188: snap("town")
			210: snap("market")
			226:
				snap("square")
				if not visible_control("TownHeader"):
					push_error("The trip did not reach the town. Check the time label and the gate.")
					quit(1)
					return false
			232: tap(KEY_F5)
			237: finish("arrived", 1)
	return false
