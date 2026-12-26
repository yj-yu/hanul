extends SubViewportContainer
## A 640px stage. Static painted planes retain their draw lists as the camera tracks.
const SIZE := Vector2i(640,360)
const SHORE := 198
const SHEET := "res://assets/sprites/directional40/general_hanmoe_rear.png"
var rng := RandomNumberGenerator.new()
var planes: Array[Node2D] = []
var depths: Array[float] = []
var water := ShaderMaterial.new()
var glow: ImageTexture
var hero: Sprite2D
var phase := 0.0
var pan := 0.0
var paused := false
var wind: Node2D
var gate := preload("star_gate.gd").new()
var grade := ShaderMaterial.new()
var age := 99.0
var dawn := false

func plane(view: SubViewport, depth: float, paint: Callable) -> Node2D:
	var layer := Node2D.new()
	view.add_child(layer)
	layer.draw.connect(paint.bind(layer))
	planes.append(layer)
	depths.append(depth)
	return layer

func _ready():
	var view := SubViewport.new()
	view.size = SIZE
	view.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	add_child(view)
	var img := Image.create(128,128,false,Image.FORMAT_RGBA8)
	for y in 128:
		for x in 128:
			var r := Vector2(x-64,y-64).length()/64.
			img.set_pixel(x,y,Color(1,1,1,pow(maxf(0.,1.-r),3)))
	glow = ImageTexture.create_from_image(img)
	plane(view,0.04,sky).add_child(gate)
	gate.position = Vector2(242,88)
	for i in 3:
		plane(view,.1+i*.08,ridge.bind(i))
	plane(view,.38,island)
	var lake := ColorRect.new()
	lake.position.y = SHORE
	lake.size = Vector2(640,360-SHORE)
	water.shader = preload("moon_water.gdshader")
	lake.material = water
	view.add_child(lake)
	var dock := plane(view,1.,pier)
	hero = Sprite2D.new()
	# The client keeps directional atlases as raw PNGs.
	var atlas := Image.new()
	if atlas.load_png_from_buffer(FileAccess.get_file_as_bytes(SHEET)) == OK:
		hero.texture = ImageTexture.create_from_image(atlas)
	else:
		push_error("Cannot decode " + SHEET)
	hero.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	hero.hframes = 20
	hero.vframes = 4
	hero.position = Vector2(315,246)
	hero.scale = Vector2(2,2)
	dock.add_child(hero)
	plane(view,1.65,canopy)
	wind = plane(view,0.,particles)

	# Capture the completed stage separately from the lake's background copy.
	var copy := BackBufferCopy.new()
	copy.copy_mode = BackBufferCopy.COPY_MODE_VIEWPORT
	view.add_child(copy)
	var overlay := ColorRect.new()
	overlay.size = SIZE
	grade.shader = preload("twilight.gdshader")
	overlay.material = grade
	view.add_child(overlay)

func awaken(point: Vector2):
	if paused or age < 2.5: return
	age = 0.
	dawn = not dawn
	grade.set_shader_parameter("dawn",dawn)
	grade.set_shader_parameter("impact",point)
	water.set_shader_parameter("impact",point)

func _input(event):
	if event is InputEventMouseButton and event.pressed and event.button_index == MOUSE_BUTTON_LEFT:
		var point := get_local_mouse_position()
		if point.y >= SHORE:
			awaken(point)
	if event is InputEventKey and event.pressed and not event.echo and event.keycode == KEY_E:
		awaken(Vector2(175,255))

func _unhandled_key_input(event):
	if event is InputEventKey and event.pressed and not event.echo and event.keycode == KEY_SPACE:
		paused = not paused

func _process(delta):
	if paused: return
	age += delta
	gate.animate(age)
	grade.set_shader_parameter("age",age)
	water.set_shader_parameter("age",age)
	phase += delta * TAU / 10. * (-1. if dawn else 1.)
	pan = lerpf(pan,Input.get_axis("ui_left","ui_right")*38.,1.-exp(-delta*5.))
	var travel := 30.*sin(phase)+pan
	for i in planes.size():
		planes[i].position.x = roundf(-travel*depths[i])
	water.set_shader_parameter("phase",phase)
	water.set_shader_parameter("moon",242.+planes[0].position.x)
	hero.position.y = 238 + roundf(sin(phase*3.)*.7)
	wind.queue_redraw()

func box(c: Node2D,x,y,w,h,col: Color):
	c.draw_rect(Rect2(roundf(x),roundf(y),w,h),col)

func halo(c: Node2D,x,y,r,col: Color):
	c.draw_texture_rect(glow,Rect2(x-r,y-r,2*r,2*r),false,col)

func sky(c: Node2D):
	rng.seed = 55
	for y in SHORE:
		box(c,-8,y,656,1,Color("0b1133").lerp(Color("53cdda"),pow(y/198.,1.35)))
	for i in 420:
		box(c,rng.randi_range(-5,645),rng.randi_range(0,134),1,1,Color(1,1,.9,rng.randf()*.85))
	halo(c,242,88,195,Color("71ffff"))
	c.draw_circle(Vector2(242,88),42,Color("fffcd9"))
	for i in 50:
		var y := rng.randi_range(63,119)
		var w := sqrt(1600.-pow(y-88.,2))
		box(c,242-w*rng.randf(),y,w*rng.randf(),2,Color("fbe9be66"))
	for i in 80:
		box(c,rng.randi_range(-50,640),rng.randi_range(65,152),rng.randi_range(15,125),1,Color("cfffee29"))

func ridge(c: Node2D,i: int):
	rng.seed = 350+i
	var ink: Color = [Color("31709b"),Color("1c5077"),Color("102f53")][i]
	var noise := FastNoiseLite.new()
	noise.seed = 82+i
	noise.frequency = .014
	for x in range(-32,673):
		var y := int(108+i*29+noise.get_noise_1d(x)*62+32*exp(-pow((x-243.)/80.,2)))
		y = mini(y,197)
		box(c,x,y,1,SHORE-y,ink)
		if i>0 and x%3 == 0:
			pine(c,x,y+3,rng.randi_range(4,14),ink)
	for y in range(85,198):
		box(c,-32,y,704,1,Color(.4,.86,.94,.46*pow((y-85.)/113.,3)))

func pine(c: Node2D,x,y,h,col):
	for k in 4:
		var a := Vector2(x,y-h+k*h*.17)
		var b := Vector2(h*(.1+k*.05),h*.45)
		c.draw_colored_polygon([a,a+b,a+Vector2(-b.x,b.y)],col)

func roof(c: Node2D,x,y,w):
	var edge := PackedVector2Array()
	for u in range(-w,w+1):
		var t := absf(float(u)/w)
		var e = y-roundf(pow(t,5)*w*.14)
		var top = y-roundf((pow(1.-t,2)*.34+.055+pow(t,5)*.14)*w)
		box(c,x+u,top,1,e-top+2,Color("10203c") if u%4 else Color("203753"))
		box(c,x+u,top,1,1,Color("77c7ce"))
		edge.append(Vector2(x+u,e))
	c.draw_polyline(edge,Color("e7a163"),1.)
	box(c,x-1,y-w*.55,2,w*.2,Color("0a1630"))

func tower(c: Node2D,x,y,w,floors):
	for i in floors:
		var h := int(w*.45)
		box(c,x-w*.65,y-h,w*1.3,h,Color("391d30"))
		for u in range(-int(w*.56),int(w*.56),5):
			box(c,x+u,y-h+4,3,h*.52,Color("ffb057") if rng.randf()>.22 else Color("984337"))
		for u in range(-int(w*.65),int(w*.65),4):
			box(c,x+u,y-6,1,6,Color("a55138"))
		box(c,x-w*.72,y-3,w*1.44,2,Color("0e162d"))
		roof(c,x,y-h,w)
		halo(c,x,y-h*.5,w,Color("ff701d55"))
		y -= h+4
		w = int(w*.82)

func island(c: Node2D):
	rng.seed = 158
	for x in range(355,682):
		var y := 178+sin(x*.07)*4+sin(x*.25)*2
		box(c,x,y,1,199-y,Color("0c1830"))
		if x%5==0: pine(c,x,y+4,rng.randi_range(9,44),Color("0e2039"))
	box(c,-45,192,192,6,Color("102039"))
	for x in range(-45,150,28):
		tower(c,x,194,rng.randi_range(12,23),1)
	tower(c,535,181,35,2)
	tower(c,436,181,54,4)
	tower(c,363,195,26,1)
	for x in range(334,682,7):
		box(c,x,190,2,8,Color("121327"))
		box(c,x,191,7,1,Color("945049"))
		if x%3==1:
			halo(c,x,190,17,Color("ff671ca0"))
			box(c,x,189,2,3,Color("ffda8a"))

func lamp(c: Node2D,x,y,s):
	box(c,x-3*s,y-52*s,6*s,54*s,Color("130f21"))
	box(c,x-3*s,y-52*s,1*s,51*s,Color("935041"))
	box(c,x-10*s,y-52*s,28*s,3*s,Color("130f21"))
	box(c,x+11*s,y-50*s,s,25*s,Color("30142a"))
	halo(c,x+12*s,y-38*s,53*s,Color("ff510ec9"))
	for j in 3:
		box(c,x+(7+j)*s,y-(43+j)*s,(11-j*2)*s,(11+j*2)*s,Color("ff9126"))
	box(c,x+10*s,y-44*s,5*s,12*s,Color("fff3aa"))
	for v in [42,39,36,33]:
		box(c,x+7*s,y-v*s,11*s,1,Color("c4472077"))
	box(c,x+11*s,y-30*s,2*s,6*s,Color("b52e22"))
	box(c,x+12*s,y-30*s,s,2*s,Color("ffc14a"))
	for v in [45,31]:
		box(c,x+9*s,y-v*s,7*s,2*s,Color("8c3023"))

func pier(c: Node2D):
	rng.seed = 84
	for y in range(243,371):
		var w := (y-162)*.9
		var seam := fmod(log(y-162.)*14.,1.)<14./(y-162.)
		box(c,320-w,y,w*2,1,Color("100e21") if seam else Color("443248").lerp(Color("1a1a32"),(y-243.)/117.))
		for j in 7:
			box(c,320+rng.randf_range(-w,w-16),y,rng.randi_range(2,17),1,Color("ffa06224"))
	for side in [-1,1]:
		for y in [247,274,325,392]:
			var x = 320+side*(y-162)*.9
			var s = (y-162.)/80.
			box(c,x-4*s,y-17*s,8*s,21*s,Color("100e1e"))
			box(c,x-4*s,y-17*s,8*s,2*s,Color("965345"))
			if y==274 or y==392:
				halo(c,x,y,48*s,Color("ff6e1644"))
				lamp(c,x,y,s)
	box(c,299,271,34,3,Color("0e0e22"))
	halo(c,315,244,53,Color("ffc86948"))

func branch(c: Node2D,p: Vector2,angle: float,length: float,n: int):
	var tip := p+Vector2.from_angle(angle)*length
	c.draw_line(p,tip,Color("100e20"),n*n*.65+1.)
	if n>0:
		for a in [-.66,.06,.57]:
			branch(c,tip,angle+a+rng.randf_range(-.3,.3),length*.72,n-1)
	else:
		for j in 44:
			var v := tip+Vector2(rng.randfn(0,12),rng.randfn(0,7))
			var ink: Color = [Color("240e29"),Color("4e112f"),Color("9b1836"),Color("db3638"),Color("ff8547")][clampi(int(2.+(v.y-tip.y)/6.+rng.randf_range(-1.,1.)),0,4)]
			box(c,v.x,v.y,rng.randi_range(2,7),rng.randi_range(1,4),ink)

func canopy(c: Node2D):
	rng.seed = 52
	branch(c,Vector2(-139,95),-.66,70,4)
	branch(c,Vector2(757,80),3.75,65,4)
	branch(c,Vector2(-94,174),-.87,98,4)
	branch(c,Vector2(745,138),3.97,91,4)
	for side in [-1,1]:
		for j in 280:
			var x := rng.randf_range(130,450)
			var base := Vector2(320+side*x,380)
			c.draw_line(base,base+Vector2(rng.randf_range(-26,26),-rng.randf_range(1.,x*.32)),Color("091023"),3.)

func particles(c: Node2D):
	rng.seed = 87
	for i in 115:
		var t := phase+rng.randf()*TAU
		var x := fposmod(rng.randf()*680+sin(t)*45.-pan,680.)-20.
		var y := fposmod(t/TAU*400.,400.)-20.
		if i%3:
			c.draw_line(Vector2(x,y),Vector2(x,y)+Vector2(4*cos(t*8),2*sin(t*6)),Color("ff8268"),1.6)
		else:
			halo(c,x,y,10,Color(1,.66,.11,.5+.49*sin(t*4)))
			box(c,x,y,1,1,Color("fff7ad"))
