extends "touch-smoke.gd"
# Check the events the game receives, including the viewport offset on a wide phone.
class MouseProbe extends Node:
    var buttons: Array[int] = []
    var positions: Array[Vector2] = []
    var moved_with_button := false

    func _input(event):
        if event is InputEventMouseButton:
            buttons.append(event.button_index if event.pressed else -event.button_index)
            positions.append(event.position)
        elif event is InputEventMouseMotion and event.button_mask & MOUSE_BUTTON_MASK_LEFT:
            moved_with_button = true

var probe := MouseProbe.new()
const A := Vector2(177, 154)
const B := Vector2(263, 154)
const C := Vector2(327, 154)

func expect(sequence: Array, label: String):
    check(probe.buttons == sequence, label + " got " + str(probe.buttons))
    probe.buttons.clear()
    probe.positions.clear()

func _process(_dt):
    ticks += 1
    if ticks > 350:
        printerr("TOUCH FAILED gesture timeout")
        quit(1)
        return false
    if not current_scene or not current_scene.scene_file_path.ends_with("Title.tscn"):
        return false
    timeline += 1
    match timeline:
        6:
            root.size = Vector2i(1560, 720)
            root.add_child(probe)
        11: tap(A)
        14:
            check(not probe.positions.is_empty() and probe.positions[0].distance_to(A) < 1, "wide tap location")
            expect([MOUSE_BUTTON_LEFT, -MOUSE_BUTTON_LEFT], "single tap")
            finger(1, A, true)
        16: drag(1, B)
        18: finger(1, B, false)
        21:
            check(probe.moved_with_button, "left-button drag")
            expect([MOUSE_BUTTON_LEFT, -MOUSE_BUTTON_LEFT], "release drag")
            finger(2, A, true)
        24: finger(3, B, true)
        26: drag(3, C)
        28: drag(3, B)
        30:
            finger(2, A, false)
            finger(3, B, false)
        33:
            check(not probe.positions.is_empty() and probe.positions[0].distance_to((A+C)/2) < 1, "pinch midpoint")
            expect([MOUSE_BUTTON_WHEEL_UP, -MOUSE_BUTTON_WHEEL_UP, MOUSE_BUTTON_WHEEL_DOWN, -MOUSE_BUTTON_WHEEL_DOWN], "pinch only")
            finger(4, A, true)
        35: finger(4, A, false, true)
        38:
            expect([], "cancelled tap")
            finger(5, A, true)
        57: finger(5, A, false)
        60:
            expect([MOUSE_BUTTON_RIGHT, -MOUSE_BUTTON_RIGHT], "long press")
            # Let the dummy audio mixer release any playing title stream before shutdown.
            for player in root.find_children("*", "AudioStreamPlayer", true, false):
                player.stop()
        69:
            print("TOUCH PASSED tap, drag, pinch, cancel and long press")
            quit(0)
    return false
