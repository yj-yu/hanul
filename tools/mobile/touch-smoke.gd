extends SceneTree
# Run the real client with --script ../tools/mobile/touch-smoke.gd -- --touch --lang=ko in a fresh user directory.
var ticks := 0
var timeline := 0
var stage := ""
var preview := OS.get_environment("HANUL_SCREENSHOTS")

func _initialize():
    change_scene_to_file("res://scenes/Main.tscn")

func finger(index: int, point: Vector2, pressed: bool, cancelled := false):
    var event := InputEventScreenTouch.new()
    event.index = index
    event.pressed = pressed
    event.canceled = cancelled
    event.position = root.get_final_transform() * point
    Input.parse_input_event(event)

func drag(index: int, point: Vector2):
    var event := InputEventScreenDrag.new()
    event.index = index
    event.position = root.get_final_transform() * point
    Input.parse_input_event(event)

func tap(point: Vector2):
    finger(0, point, true)
    finger(0, point, false)

func check(ok: bool, message: String):
    if not ok:
        printerr("TOUCH FAILED ", message)
        quit(2)

func snap(label: String):
    if preview and DisplayServer.get_name() != "headless":
        root.get_texture().get_image().save_png(preview + "/" + label + ".png")

func _process(_dt):
    ticks += 1
    if ticks > 500:
        printerr("TOUCH FAILED timed out ", stage)
        quit(3)
    var scene := current_scene.scene_file_path if current_scene else ""
    if stage != scene:
        stage = scene
        timeline = 0
        print("TOUCH scene ", stage)
    timeline += 1
    if scene.ends_with("Title.tscn"):
        match timeline:
            10: root.size = Vector2i(1560, 720)
            23: tap(Vector2(535, 310))
            32:
                snap("guide")
                tap(Vector2(320, 301))
            45:
                check(root.has_node("PhoneControls/TouchDeck"), "touch controls not attached")
                snap("title")
                tap(Vector2(535, 168))
            62:
                snap("setup")
                tap(Vector2(423, 294))
    if scene.ends_with("Battle.tscn"):
        match timeline:
            16:
                snap("battle")
                finger(1, Vector2(67, 267), true)
                drag(1, Vector2(105, 240))
                finger(2, Vector2(592, 266), true)
            19:
                check(Input.is_key_pressed(KEY_D) and Input.is_key_pressed(KEY_W), "diagonal movement")
                check(Input.is_key_pressed(KEY_SPACE), "simultaneous attack")
                snap("held")
                finger(2, Vector2(592, 266), false)
                drag(1, Vector2(44, 267))
            21:
                check(Input.is_key_pressed(KEY_A) and not Input.is_key_pressed(KEY_W), "steering")
                check(not Input.is_key_pressed(KEY_SPACE), "attack release")
                finger(1, Vector2(44, 267), false, true)
            24:
                check(not Input.is_key_pressed(KEY_A), "cancelled movement")
                tap(Vector2(23, 146))
            27:
                snap("menu")
                tap(Vector2(100, 120))
                tap(Vector2(23, 105))
            31:
                snap("folded")
                print("TOUCH PASSED skirmish, movement, attack, steering, cancellation and menu")
                quit(0)
    return false
