#version 330 core

in vec3 vertexPositionIn; // position attribute from MeshData

uniform mat4 projectionMatrix;
uniform mat4 modelViewMatrix;

void main(void)
{
    gl_Position = projectionMatrix * modelViewMatrix * vec4(vertexPositionIn, 1.0);
    gl_PointSize = 8.0; // size of the dot in pixels
}