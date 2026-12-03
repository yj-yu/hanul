shader_type spatial;
render_mode cull_disabled;

varying vec2 basin;
varying vec3 painted;
varying float brine;

void vertex() {
    basin = VERTEX.xz;
    painted = COLOR.rgb;
    brine = UV.x;
}

void fragment() {
    float water = brine;
    float shimmer = sin(basin.x * 0.18 + basin.y * 0.43 + TIME * 0.55);
    float cloud_shape = sin(basin.x * 0.22 + cos(basin.y * 0.13) * 0.72)
        + cos(basin.y * 0.33 + basin.x * 0.04 + shimmer * 0.06);
    float clouds = smoothstep(-0.12, 0.95, cloud_shape);
    float reflectance = pow(1.0 - clamp(dot(normalize(VIEW), normalize(NORMAL)), 0.0, 1.0), 2.0);
    vec3 basin_color = mix(vec3(0.20, 0.40, 0.41), vec3(0.68, 0.79, 0.76), 0.57 * clouds + 0.29 * reflectance);
    float crest = smoothstep(0.975, 1.0, sin(basin.y * 1.62 + basin.x * 0.25 + TIME * 0.43 + shimmer * 0.25));
    basin_color += vec3(0.13, 0.15, 0.12) * crest * (0.13 + 0.24 * clouds);

    ALBEDO = mix(painted, basin_color, water);
    ROUGHNESS = mix(0.90, 0.19, water);
    SPECULAR = mix(0.23, 0.62, water);
    EMISSION = basin_color * water * 0.025;
}
