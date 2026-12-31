extends "portrait-smoke.gd"
# Start a ruler as Cheonwon. Compare candidates, keep an unfinished custom
# draft, select a new one, then verify that pinching the map never issues a tap.
var original: PackedByteArray
var partial: PackedByteArray
var target: PackedByteArray
var overview: PackedByteArray

func sample(x:int, y:int, width:int, height:int) -> PackedByteArray:
    return root.get_texture().get_image().get_region(Rect2i(2*x,2*y,2*width,2*height)).get_data()

func _process(_delta):
    ticks += 1
    check(ticks < 360, "draft timeout at " + stage)
    if not current_scene:
        return false
    if prior_id != current_scene.get_instance_id():
        prior_id = current_scene.get_instance_id()
        stage = current_scene.scene_file_path.get_file().get_basename()
        timeline = 0
    timeline += 1
    if stage == "Title":
        match timeline:
            16: press(124,480)
            26: press(120,477)
            36: press(314,539)
            46: press(78,675)
    if stage == "HeroSetup":
        match timeline:
            10: press(270,359)
            16:
                var field := root.gui_get_focus_owner() as LineEdit
                check(field != null, "edit the chosen name")
                if field:
                    field.text = "세연"
                    field.text_submitted.emit(field.text)
            21: press(318,481)
            25: press(318,541)
            30: press(171,286)
            35: press(129,359)
            42:
                partial = sample(20,310,320,332)
                press(62,294)
            48:
                original = sample(10,58,340,584)
                snap("custom")
                press(63,672)
            55:
                snap("compare")
                press(298,27)
            62:
                snap("alternative")
                press(85,672)
            69:
                check(original == sample(10,58,340,584), "keep edited name, portrait and age")
                press(170,288)
            76:
                check(partial == sample(20,310,320,332), "keep unspent points")
                press(62,289)
            81: press(63,672)
            87: press(236,672)
            95:
                check(original != sample(10,58,340,584), "accept a new candidate")
                snap("accepted")
                press(171,286)
            103: press(60,671)
            109: press(49,280)
            115:
                snap("training")
                press(217,671)
            121: press(223,678)
    if stage == "Campaign":
        match timeline:
            12: press(305,28)
            32: press(104,96)
            39: press(203,358)
            47:
                snap("route")
                target = sample(17,570,326,54)
                overview = sample(10,100,340,453)
                phone(0,139,232,"down")
                phone(1,213,326,"down")
            49:
                phone(0,54,160,"move")
                phone(1,285,422,"move")
            52:
                phone(0,54,160,"up")
                phone(1,285,422,"up")
            59:
                snap("zoom")
                check(target == sample(17,570,326,54), "pinch preserves the route")
                check(overview != sample(10,100,340,453), "pinch enlarged the chart")
                press(309,27)
            66:
                check(overview == sample(10,100,340,453), "return to the full chart")
                press(246,665)
            72:
                snap("orders")
                press(25,27)
            79:
                check(target == sample(17,570,326,54), "back from orders preserves target")
                press(25,27)
            85:
                check(not paused,"close war map")
                print("TOUCH PASSED commander comparison, training, chart pinch and route")
                quit(0)
    return false
