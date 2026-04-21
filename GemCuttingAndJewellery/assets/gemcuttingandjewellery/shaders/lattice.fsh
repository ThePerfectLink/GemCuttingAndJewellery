#version 330 core

out vec4 outColor;

void main(void)
{
    // gl_PointCoord goes from 0..1 across the point sprite
    // Compute distance from center of the point
    vec2  coord = gl_PointCoord - vec2(0.5);
    float dist  = length(coord);

    // Discard fragments outside the circle
    if (dist > 0.5) discard;

    // Glow: bright center fading to transparent edge
    float glow    = 1.0 - smoothstep(0.0, 0.5, dist);
    float alpha   = pow(glow, 2.0); // sharpen the falloff

    outColor = vec4(0.4, 0.8, 1.0, alpha); // blue-white glow color
}