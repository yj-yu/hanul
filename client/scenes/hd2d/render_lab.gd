extends Control
## Standalone presentation study. Its clock and transforms belong to the preview.

const VIEW_SIZE := Vector2i(640, 360)
const ACTOR_HEIGHT := 40
const ROCK := "res://assets/hd2d/props/rock_01_1k.gltf.png"

var world: Node3D
var sun: DirectionalLight3D
var lantern: OmniLight3D
var atmosphere: Environment
var actor: Sprite3D
var contact: MeshInstance3D
var status: Label
var night := false
var low := false
var walk_time := 0.0
var measurement := 0.0
var outfit := 0
var outfits: Array[ImageTexture] = []


func _ready() -> void:
	var panel := SubViewportContainer.new()
	panel.size = Vector2(VIEW_SIZE)
	panel.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	add_child(panel)
	var viewport := SubViewport.new()
	viewport.size = VIEW_SIZE
	viewport.own_world_3d = true
	viewport.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	panel.add_child(viewport)
	world = Node3D.new()
	viewport.add_child(world)
	build_lighting()
	build_terrain()
	build_actor()
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.position = Vector3(8.4, 7.0, 11.5)
	camera.look_at(Vector3(0, 0.55, 0))
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = 9.2
	camera.far = 45.0
	camera.current = true
	status = Label.new()
	status.position = Vector2(8, 7)
	status.add_theme_font_size_override("font_size", 12)
	status.add_theme_color_override("font_shadow_color", Color.BLACK)
	status.add_theme_constant_override("shadow_offset_x", 1)
	status.add_theme_constant_override("shadow_offset_y", 1)
	add_child(status)
	update_status()


func build_lighting() -> void:
	atmosphere = Environment.new()
	atmosphere.background_mode = Environment.BG_COLOR
	atmosphere.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	var environment := WorldEnvironment.new()
	environment.environment = atmosphere
	world.add_child(environment)
	sun = DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-52, -38, 0)
	sun.directional_shadow_max_distance = 24
	world.add_child(sun)
	lantern = OmniLight3D.new()
	lantern.position = Vector3(0.45, 1.38, -1.96)
	lantern.light_color = Color("#ffc072")
	lantern.omni_range = 4.6
	world.add_child(lantern)
	apply_lighting()


func apply_lighting() -> void:
	atmosphere.background_color = Color("#171f39") if night else Color("#657e86")
	atmosphere.ambient_light_color = Color("#8297cf") if night else Color("#c1ced2")
	atmosphere.ambient_light_energy = 0.48 if night else 0.63
	sun.light_color = Color("#a0b9ff") if night else Color("#ffe0ae")
	sun.light_energy = 0.38 if night else 0.92
	sun.shadow_enabled = not low
	lantern.light_energy = 1.8 if night else 0.0
	if actor:
		actor.modulate = Color("#abbde2") if night else Color.WHITE


func block(location: Vector3, dimensions: Vector3, material: StandardMaterial3D) -> void:
	var primitive := BoxMesh.new()
	primitive.size = dimensions
	var mesh := MeshInstance3D.new()
	mesh.mesh = primitive
	mesh.material_override = material
	mesh.position = location
	world.add_child(mesh)


func surface(color: Color) -> StandardMaterial3D:
	var material := StandardMaterial3D.new()
	material.albedo_color = color
	material.roughness = 1.0
	return material


func build_terrain() -> void:
	var grass := surface(Color("#5c724c"))
	var road := surface(Color("#a18762"))
	var road_edge := surface(Color("#85764f"))
	var stone := surface(Color("#63696a"))
	var plaster := surface(Color("#b9b292"))
	var roof := surface(Color("#394953"))
	var wood := surface(Color("#594737"))
	var brass := surface(Color("#c69449"))
	block(Vector3(0, -0.18, 0), Vector3(17, 0.36, 13), grass)
	block(Vector3(0, 0.014, 0.45), Vector3(16, 0.028, 2.52), road_edge)
	block(Vector3(0, 0.019, 0.45), Vector3(15.8, 0.023, 2.31), road)
	block(Vector3(-1.4, 0.2, -2.8), Vector3(6.2, 0.4, 3.4), stone)
	for x in [-3.2, -0.3]:
		block(Vector3(x, 0.95, -3), Vector3(2.3, 1.1, 1.6), plaster)
		block(Vector3(x, 0.83, -2.18), Vector3(0.53, 0.86, 0.08), wood)
		for dx in [-0.85, 0.85]:
			block(Vector3(x + dx, 0.96, -2.16), Vector3(0.095, 1.1, 0.13), wood)
		block(Vector3(x, 1.37, -2.15), Vector3(2.34, 0.10, 0.14), wood)
		block(Vector3(x, 0.45, -2.03), Vector3(0.74, 0.16, 0.37), stone)
		for tier in range(3):
			var width := 2.65 - tier * 0.34
			block(Vector3(x, 1.53 + tier * 0.15, -3),
				Vector3(width, 0.16, 2.03 - tier * 0.36), roof)
	for x in [-4.0, -2.4, 2.5, 4.0]:
		block(Vector3(x, 0.24, 2.15), Vector3(0.64, 0.48, 0.48), stone)
	block(Vector3(0.45, 1.41, -2.05), Vector3(0.15, 0.22, 0.16), brass)
	var image := Image.new()
	if FileAccess.file_exists(ROCK) and image.load_png_from_buffer(FileAccess.get_file_as_bytes(ROCK)) == OK:
		var rock := Sprite3D.new()
		rock.texture = ImageTexture.create_from_image(image)
		rock.texture_filter = BaseMaterial3D.TEXTURE_FILTER_NEAREST
		rock.alpha_cut = SpriteBase3D.ALPHA_CUT_DISCARD
		rock.billboard = BaseMaterial3D.BILLBOARD_FIXED_Y
		rock.pixel_size = 0.027
		var metadata: Variant = JSON.parse_string(FileAccess.get_file_as_string(ROCK + ".json"))
		if metadata is Dictionary and metadata.get("ground_anchor_px") is Array:
			var anchor: Array = metadata["ground_anchor_px"]
			if anchor.size() == 2:
				rock.offset = Vector2(image.get_width() * 0.5 - float(anchor[0]),
					float(anchor[1]) - image.get_height() * 0.5)
		rock.position = Vector3(3.0, 0.01, -1.25)
		world.add_child(rock)


func make_atlas(coat: Color, trim: Color) -> ImageTexture:
	var atlas := Image.create(24 * 4, ACTOR_HEIGHT, false, Image.FORMAT_RGBA8)
	var edge := Color("#183332")
	for frame in range(4):
		var x := 24 * frame
		var stride := [0, 3, 0, -3][frame] as int
		atlas.fill_rect(Rect2i(x + 10, 3, 6, 7), edge)
		atlas.fill_rect(Rect2i(x + 11, 5, 5, 5), Color("#e0aa76"))
		atlas.fill_rect(Rect2i(x + 7, 10, 12, 20), edge)
		atlas.fill_rect(Rect2i(x + 8, 11, 10, 17), coat)
		atlas.fill_rect(Rect2i(x + 9, 11, 8, 2), coat.lightened(0.25))
		atlas.fill_rect(Rect2i(x + 8, 14, 3, 9), coat.darkened(0.28))
		atlas.fill_rect(Rect2i(x + 8, 21, 10, 2), trim)
		atlas.fill_rect(Rect2i(x + 14, 20, 5, 5), trim.darkened(0.35))
		atlas.fill_rect(Rect2i(x + 8 + stride, 29, 4, 10), edge)
		atlas.fill_rect(Rect2i(x + 13 - stride, 29, 4, 9), edge)
	return ImageTexture.create_from_image(atlas)


func build_actor() -> void:
	outfits = [make_atlas(Color("#2a736c"), Color("#dbac54")),
		make_atlas(Color("#8e483d"), Color("#e2c98f"))]
	actor = Sprite3D.new()
	actor.texture = outfits[0]
	actor.hframes = 4
	actor.pixel_size = 0.034
	actor.offset = Vector2(0, 19)
	actor.position = Vector3(0, 0.055, 0.7)
	actor.texture_filter = BaseMaterial3D.TEXTURE_FILTER_NEAREST
	actor.alpha_cut = SpriteBase3D.ALPHA_CUT_DISCARD
	actor.billboard = BaseMaterial3D.BILLBOARD_FIXED_Y
	actor.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	world.add_child(actor)
	# An inexpensive contact cue for a sprite with intentionally stable colors.
	var oval := CylinderMesh.new()
	oval.top_radius = 0.24
	oval.bottom_radius = 0.24
	oval.height = 0.004
	oval.radial_segments = 16
	contact = MeshInstance3D.new()
	contact.mesh = oval
	contact.scale = Vector3(1, 1, 0.65)
	contact.material_override = surface(Color("#655744"))
	contact.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	world.add_child(contact)


func _process(delta: float) -> void:
	measurement += delta
	var movement := Vector2(
		float(Input.is_physical_key_pressed(KEY_D)) - float(Input.is_physical_key_pressed(KEY_A)),
		float(Input.is_physical_key_pressed(KEY_S)) - float(Input.is_physical_key_pressed(KEY_W)))
	move_actor(movement, delta)
	if measurement >= 1.0:
		measurement = 0.0
		update_status()


func move_actor(movement: Vector2, delta: float) -> void:
	var direction := movement.normalized()
	var prior := actor.position
	actor.position.x = clampf(prior.x + direction.x * delta * 2.4, -5.5, 5.5)
	actor.position.z = clampf(prior.z + direction.y * delta * 2.4, -0.65, 1.55)
	if not actor.position.is_equal_approx(prior):
		walk_time += delta
		if not is_zero_approx(direction.x):
			actor.flip_h = direction.x < 0
		actor.frame = int(walk_time * 8.0) % actor.hframes
	else:
		walk_time = 0
		actor.frame = 0
	contact.position = Vector3(actor.position.x, 0.034, actor.position.z)


func _unhandled_key_input(event: InputEvent) -> void:
	if not event is InputEventKey or not event.pressed or event.echo:
		return
	match event.physical_keycode:
		KEY_N: night = not night
		KEY_Q: low = not low
		KEY_E:
			outfit = (outfit + 1) % outfits.size()
			actor.texture = outfits[outfit]
		_: return
	apply_lighting()
	update_status()


func update_status() -> void:
	status.text = "WASD Move   E Outfit   N Day / Night   Q Shadows   %s   %d FPS" % [
		"LOW" if low else "STANDARD", Engine.get_frames_per_second()
	]
