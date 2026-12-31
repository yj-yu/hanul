extends "touch-smoke.gd"
# Touch positions come from the phone screen. The global canvas transform
# deliberately changes between menu, map, battle and inspection.
var prior_id := 0
var returned := false

func phone(index: int, x: float, y: float, phase: String):
    var p := Vector2(x,y) * root.size.x / 360.0
    if phase == "move":
        var motion := InputEventScreenDrag.new()
        motion.index = index
        motion.position = p
        Input.parse_input_event(motion)
        return
    var event := InputEventScreenTouch.new()
    event.index = index
    event.pressed = phase == "down"
    event.canceled = phase == "cancel"
    event.position = p
    Input.parse_input_event(event)

func press(x: float, y: float):
    phone(0,x,y,"down")
    phone(0,x,y,"up")

func _process(_delta):
    ticks += 1
    check(ticks < 520, "timeout at " + stage)
    if not current_scene:
        return false
    if prior_id != current_scene.get_instance_id():
        returned = stage == "Campaign"
        prior_id = current_scene.get_instance_id()
        stage = current_scene.scene_file_path.get_file().get_basename()
        timeline = 0
    timeline += 1
    if stage == "Title":
        match timeline:
            10:
                check(root.get_texture().get_image().get_size() == Vector2i(720,1440), "portrait frame")
                check(root.has_node("PhoneControls/TouchDeck"), "missing deck")
                snap("title")
                press(307,681)
            18:
                snap("guide")
                press(170,682)
            # The reader handles Back itself. Returning through both close
            # targets must still let this same player start a skirmish.
            24: press(43,682)
            30: press(86,679)
            38:
                snap("achievements")
                press(26,27)
            48: press(240,679)
            56:
                snap("credits")
                press(81,682)
            66: press(27,29)
            73: press(98,587)
            81:
                snap("setup")
                press(180,676)
    if stage == "Battle":
        match timeline:
            16:
                snap("battle")
                phone(1,81,637,"down")
                phone(1,117,605,"move")
                phone(2,299,662,"down")
            19:
                check(Input.is_key_pressed(KEY_D) and Input.is_key_pressed(KEY_W), "portrait steering")
                check(Input.is_key_pressed(KEY_SPACE), "portrait simultaneous attack")
                snap("held")
                phone(1,117,605,"cancel")
                phone(2,299,662,"up")
            23:
                check(not Input.is_key_pressed(KEY_D) and not Input.is_key_pressed(KEY_SPACE), "release")
                press(52,493)
            30:
                snap("orders")
                press(66,586)
            33: press(66,644)
            38:
                snap("march")
                press(210,303)
            44: press(27,29)
            50:
                check(paused, "opening the menu pauses combat")
                snap("menu")
                press(180,673)
            55:
                check(not paused,"menu returns to combat")
                print("TOUCH PASSED portrait battle and menu")
                quit(0)
    if stage != "Campaign":
        return false
    if returned:
        if timeline == 20:
            snap("loaded")
            check(not paused,"reload must unpause the scene tree")
            print("TOUCH PASSED portrait campaign save and reload")
            quit(0)
        return false
    match timeline:
        12:
            check(not FileAccess.file_exists("user://saves/quick.hsav"), "requires empty saves")
            snap("prologue")
            press(304,32)
        36:
            snap("atlas")
            press(45,680)
        48:
            snap("realm")
            press(94,210)
        56:
            snap("county")
            press(27,29)
        63: press(27,29)
        74: press(27,29)
        80:
            check(paused, "pause before save")
            press(180,108)
        95:
            check(FileAccess.file_exists("user://saves/quick.hsav"), "quick save")
            check(not paused, "resume after save")
            snap("saved")
            press(27,29)
        102: press(177,251)
        110:
            snap("records")
            press(150,207)
        118:
            snap("confirm")
            press(150,207)
    return false
