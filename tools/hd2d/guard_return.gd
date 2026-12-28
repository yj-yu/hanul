extends "maenaru_capture.gd"

## Start at Five Places 4 in an isolated quick slot. Inputs only, 12 fps.
var folder := OS.get_environment("HEARING_OUTPUT")
var short := "--meet-short" in OS.get_cmdline_user_args()
var check_save := "--meet-reload" in OS.get_cmdline_user_args()
var stop_early := "--meet-cancel" in OS.get_cmdline_user_args()
var entered := -1
var verdict := -1

func snap(label: String) -> void:
    root.get_texture().get_image().save_png(folder + "/" + label + ".png")
    print(frame, " shot ", label)
    for b in root.find_children("*", "Label", true, false):
        if b.is_visible_in_tree() and ("곁에" in b.text or "호위" in b.text or "close" in b.text or "guard" in b.text):
            print("  ", b.text)
    for b in root.find_children("MeetGuard", "Button", true, false):
        if b.is_visible_in_tree(): print("  ", b.text)

func meet() -> void:
    key(KEY_CTRL, true)
    for down in [true, false]:
        var ev := InputEventKey.new()
        ev.keycode = KEY_N
        ev.physical_keycode = KEY_N
        ev.ctrl_pressed = true
        ev.pressed = down
        Input.parse_input_event(ev)
    key(KEY_CTRL, false)
    print(frame, " Ctrl+N")

func _process(_delta: float) -> bool:
    frame += 1
    if frame == finish + 1: unload_current_scene()
    if frame >= finish + 13: return true
    if not current_scene: return false
    if current_scene.scene_file_path.ends_with("/Campaign.tscn"):
        if entered < 0 and not check_save:
            match frame:
                15: tap(KEY_ESCAPE)
                27: tap(KEY_3)
                49: tap(KEY_ENTER)
                114:
                    snap("no-battle")
                    return true
            return false
        if returned < 0:
            returned = frame
            finish = frame + 115
        match frame - returned:
            24: snap("map")
            38: tap(KEY_ESCAPE)
            49:
                if not check_save: tap(KEY_F5)
            65: tap(KEY_Z)
            89: snap("book")
        return false
    if not current_scene.scene_file_path.ends_with("/Battle.tscn"): return frame > 500
    if entered < 0:
        entered = frame
        print(frame, " battle")
        finish = entered + (173 if short else 805)
    var age := frame - entered
    match age:
        6: tap(KEY_F3)
        10: tap(KEY_O)
        24: tap(KEY_F6)
        43: tap(KEY_N)
        44: key(KEY_D, true)
        117: key(KEY_D, false)
        122: meet()
        125:
            if stop_early: key(KEY_D, true)
        130:
            if stop_early: key(KEY_D, false)
        166: tap(KEY_N)
        180: tap(KEY_F6)
        185: tap(KEY_F1)
        190: tap(KEY_TAB)

    if age in [55, 105, 118, 129, 135, 142, 159, 172, 204, 337, 449, 644]: snap(str(age))
    if age > 260 and age % 9 == 0 and verdict < 0:
        for b in root.find_children("*", "Button", true, false):
            if b.is_visible_in_tree() and "[Enter]" in b.text:
                verdict = age
                break
    if age == verdict + 17 and verdict >= 0: snap("result")
    if age == verdict + 62 and verdict >= 0: tap(KEY_ENTER)
    if age == 760 and verdict < 0: tap(KEY_ENTER)
    return false
