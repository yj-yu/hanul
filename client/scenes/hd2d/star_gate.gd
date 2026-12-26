extends Node2D
## Local origin is the middle of the 42px moon. Driven by the scene clock.
const GOLD := Color("ffcf68")
const LIGHT := Color("fff4bd")
var elapsed := -1.0

func animate(age: float) -> void:
	visible = age >= 0.0 and age < 3.0
	if visible:
		elapsed = age
		self_modulate.a = smoothstep(0.0, 0.34, age) * (1.0 - smoothstep(2.15, 3.0, age))
		queue_redraw()

func _diamond(p: Vector2, r: float) -> void:
	var x := Vector2.RIGHT * r
	var y := Vector2.DOWN * r * 1.6
	draw_circle(p, r * 2.5, Color(1.0, 0.59, 0.11, 0.14))
	draw_colored_polygon([p-x, p-y, p+x, p+y], GOLD)
	draw_circle(p, r * 0.52, LIGHT)

func _draw() -> void:
	if elapsed < 0.0:
		return
	var pulse := sin(elapsed * TAU)
	var spread := smoothstep(0.0, 0.56, elapsed)
	var radius := 47.0 + spread * 12.0 + pulse
	var spin := elapsed * 0.42
	draw_arc(Vector2.ZERO, 45.0, 0, TAU, 96, GOLD)
	draw_arc(Vector2.ZERO, radius, 0, TAU, 128, Color("ffdb86aa"))
	for i in 48:
		var ray := Vector2.from_angle(i * TAU / 48.0 - spin)
		draw_line(ray*47.0, ray*(51.0 if i % 3 == 0 else 48.0), GOLD)
	for i in 8:
		var angle := spin + i * TAU / 8.0
		var ray := Vector2.from_angle(angle)
		draw_arc(Vector2.ZERO, radius+4, angle+0.13, angle+TAU/8.0-0.13, 16, GOLD)
		_diamond(ray*radius, 3.6 + pulse*0.6 if i%2 == 0 else 2.0)
		var apex := Vector2.from_angle(angle+TAU/16.0) * (radius+13.0)
		draw_line(ray*radius, apex, Color("ffdf936b"))
		draw_line(apex, Vector2.from_angle(angle+TAU/8.0)*radius, Color("ffdf936b"))
		draw_circle(apex, 1.4, LIGHT)
