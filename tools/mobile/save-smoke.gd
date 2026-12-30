extends "touch-smoke.gd"
# Use a fresh profile and --touch --campaign --speed=0 --scenario=border --seed=3 --fast-forward=300.
var prior_id: int
var reloaded := false

func _process(_dt):
    ticks += 1
    if ticks > 420:
        printerr("TOUCH FAILED campaign reload")
        quit(1)
        return false
    if not current_scene or not current_scene.scene_file_path.ends_with("Campaign.tscn"):
        return false

    if not prior_id:
        prior_id = current_scene.get_instance_id()
        if FileAccess.file_exists("user://saves/quick.hsav"):
            printerr("TOUCH FAILED requires an empty test profile")
            quit(2)
            return false
    elif prior_id != current_scene.get_instance_id() and not reloaded:
        reloaded = true
        timeline = 0
    timeline += 1
    if reloaded:
        if timeline == 24:
            snap("resumed")
            print("TOUCH PASSED campaign quick save and reload")
            quit(0)
        return false

    match timeline:
        12: tap(Vector2(24, 187)) # Skip the opening with the back button.
        42:
            snap("campaign")
            tap(Vector2(23, 146))
        45:
            snap("actions")
            tap(Vector2(183, 102))
        60:
            snap("saved")
            check(FileAccess.file_exists("user://saves/quick.hsav"), "quick save")
            tap(Vector2(23, 146))
        64: tap(Vector2(274, 102))
        72:
            snap("confirm")
            tap(Vector2(592, 266))
    return false
