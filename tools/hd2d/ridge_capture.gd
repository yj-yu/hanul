extends "maenaru_capture.gd"

## A short input-only pass from Five Places 4. Leave the road event for later.
var entered := -1
var focus := "--ridge-focus" in OS.get_cmdline_user_args()
var quick := "--ridge-check" in OS.get_cmdline_user_args()
var roadside := "--ridge-roadside" in OS.get_cmdline_user_args()
var folder := OS.get_environment("HEARING_OUTPUT")

func snap(n: int) -> void:
    root.get_texture().get_image().save_png(folder + "/ridge" + str(n) + ".png")
    print(frame, " shot ", n)

func _process(_delta: float) -> bool:
    frame += 1
    if frame == finish + 1:
        unload_current_scene()
    if frame >= finish + 13:
        return true
    if not current_scene: return roadside and frame >= 138
    if current_scene.scene_file_path.ends_with("/Campaign.tscn"):
        if roadside:
            match frame:
                23: snap(0)
                67: tap(KEY_1)
                87: snap(1)
                131: unload_current_scene()
            return frame >= 138
        match frame:
            15: tap(KEY_ESCAPE)
            27: tap(KEY_3)
            49: tap(KEY_ENTER)
            120:
                snap(-1)
                print("No battle")
                return true
        return false
    if not current_scene.scene_file_path.ends_with("/Battle.tscn"):
        return frame > 360
    if entered < 0:
        entered = frame
        print(frame, " battle")
        finish = frame + (125 if quick else 287)
    var age := frame - entered
    match age:
        6: tap(KEY_F3)
        10: tap(KEY_O)
        24: tap(KEY_F6 if focus else KEY_F8)
        33:
            if not focus: tap(KEY_F8)
        43:
            if focus: tap(KEY_N)
        44: key(KEY_D, true)
        76: tap(KEY_Q)
        103: tap(KEY_R)
        117:
            key(KEY_D, false)
            key(KEY_SPACE, true)
        140: tap(KEY_E)
        163:
            if focus: tap(KEY_N)
        172: tap(KEY_BRACKETRIGHT)
        195: tap(KEY_BRACKETRIGHT)
        221:
            key(KEY_SPACE, false)
            tap(KEY_F6 if focus else KEY_F8)
        252: tap(KEY_TAB)
    if age in [17, 55, 84, 112, 156, 200, 241, 272]: snap(age)
    return false
