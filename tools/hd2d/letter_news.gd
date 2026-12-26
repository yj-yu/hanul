extends "wage_capture.gd"

## --wage-news from a completed fruit delivery. Follow the live appointment
## report into the letter offer without saving, reloading or skipping a tick.
var report_at := -1
var offer_at := -1

func _process(delta: float) -> bool:
	if stage == Stage.END or (report_at < 0 and not visible_control("HearthNews")):
		return super._process(delta)
	frame += 1
	if report_at < 0:
		report_at = frame
	if frame - report_at == 8:
		card = "HearthNews"
		read_labels()
	var step := frame - report_at - 72
	if step in [0, 1, 2] and not pointer_step("WriteLetter", step):
		finish("appointment did not open a correspondence", 1)
	elif step > 2 and visible_control("LetterOffer"):
		if offer_at < 0:
			offer_at = frame
			card = "LetterOffer"
		if frame - offer_at == 8:
			read_labels()
		if frame - offer_at == 72:
			complete("LetterOffer", 12)
	elif step > 60:
		finish("letter offer missing", 1)
	return false
