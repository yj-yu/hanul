extends "guard_home.gd"

## Six fixed fps. Use an isolated v37 Gate (before the walk) or Street (after) quick save.
## --guard-street --guard-follow --tale-tell or --tale-listen. Writes F5 after the performance.
## Add --tale-rejoin to cancel once before answering, --tale-click to pick a row with the mouse.
var tell := "--tale-tell" in args
var escorted := false
var invited := -1
var seated := -1
var answered := -1
var left_once := false

func shift_e() -> void:
	press(KEY_SHIFT, true)
	press(KEY_E, true, true)
	press(KEY_E, false, true)
	press(KEY_SHIFT, false)

func follow_lantern(t: int) -> void:
	if answered >= 0:
		match t - answered:
			9: snap("steam")
			25: snap("story")
			34: snap("guest")
			53: tap(KEY_ESCAPE)
			60:
				if visible_control("TownHeader"):
					snap("blocked")
					finish("still seated", 1)
				else: tap(KEY_F5)
			68: tap(KEY_Z)
			76: snap("book")
			78: finish("tale", 1)
		return
	if t > 302:
		snap("blocked")
		finish("no table", 1)
		return
	var panel := visible_control("TownAction")
	var words := ""
	if panel and panel.get_child_count() > 1 and panel.get_child(1) is Label:
		words = (panel.get_child(1) as Label).text.strip_edges()
	if words != last_name:
		print(frame, " near ", words)
		last_name = words
	if t < 18: return
	if invited < 0 and ("이야기판" in words or "Stories by the inn" in words):
		invited = t
	if invited >= 0:
		if t == invited + 3: snap("return" if left_once else "invitation")
		if t == invited + 8: shift_e()
	elif not escorted and "Shift+E" in words:
		escorted = true
		shift_e()
	# The old caption can remain in the tree for one frame after Esc.
	if invited >= 0 and t > invited + 8 and seated < 0 and ("들려주기" in words or "Tell the tale" in words):
		seated = t
	if seated >= 0:
		if t == seated + 6 and not left_once and "--tale-rejoin" in args:
			snap("before_leave")
			tap(KEY_ESCAPE)
			left_once = true
			seated = -1
			invited = -1
			return
		if t == seated + 9: snap("table")
		if t == seated + 15:
			answered = t
			if "--tale-click" in args:
				var row := (panel.get_child(1) as Label).get_global_rect()
				for down in [true, false]:
					var hit := InputEventMouseButton.new()
					hit.button_index = MOUSE_BUTTON_LEFT
					hit.pressed = down
					hit.position = row.position + row.size * Vector2(0.3, 0.75 if tell else 0.25)
					root.push_input(hit, true)
				print(frame, " click ", 2 if tell else 1)
			else:
				tap(KEY_2 if tell else KEY_1)
