using Godot;

/// <summary>
/// The pistol shrimp's flash bubble going off near you (issue #56, the real snap's flash of light): the view whites out,
/// then fades back through a soft blur with glowing edges as your eyes adjust. Driven by
/// <see cref="PlayerAfflictions.FlashLeft"/>; drawn over the world and the visor goo but under the HUD, so the crosshair
/// stays sharp. Shown for a couple of frames at start so the shader is compiled before the first flash.
/// </summary>
public partial class FlashBlind : ColorRect
{
	PlayerSurvivor player;
	ShaderMaterial material;
	int warm = 3;

	public static FlashBlind Create( PlayerSurvivor player )
	{
		var f = new FlashBlind { player = player, Name = "Flash Blind", MouseFilter = MouseFilterEnum.Ignore, Color = Colors.White };
		f.SetAnchorsPreset( LayoutPreset.FullRect );
		return f;
	}

	public override void _Ready()
	{
		material = new ShaderMaterial { Shader = ShaderPrep.Shared( Code ) };
		material.SetShaderParameter( "white", 0f );
		material.SetShaderParameter( "blur", 0f );
		Material = material;
	}

	public override void _Process( double delta )
	{
		var af = player?.Afflictions;
		var (white, blur) = af is null || DevFlags.HideHud || PlayerSurvivor.LocalDead ? (0f, 0f) : af.FlashLook;
		if ( warm > 0 ) { warm--; Visible = true; white = blur = 0f; }
		else Visible = blur > 0.001f || white > 0.001f;
		if ( !Visible ) return;
		material.SetShaderParameter( "white", white );
		material.SetShaderParameter( "blur", blur );
	}

	const string Code = @"
shader_type canvas_item;
uniform sampler2D screen : hint_screen_texture, filter_linear_mipmap;
uniform float white = 0.0;
uniform float blur = 0.0;
void fragment() {
	vec2 uv = SCREEN_UV;
	// Blur: a lower mip, plus a few taps round it so it looks soft, not blocky.
	float lod = blur * 4.5;
	vec2 px = blur * 0.006 * vec2(1.0, SCREEN_PIXEL_SIZE.x / SCREEN_PIXEL_SIZE.y);
	vec3 c = textureLod(screen, uv, lod).rgb * 0.4;
	c += textureLod(screen, uv + vec2(px.x, px.y), lod).rgb * 0.15;
	c += textureLod(screen, uv - vec2(px.x, px.y), lod).rgb * 0.15;
	c += textureLod(screen, uv + vec2(px.x, -px.y), lod).rgb * 0.15;
	c += textureLod(screen, uv - vec2(px.x, -px.y), lod).rgb * 0.15;
	// Overexposed while it fades: brights bloom, edges glow a cold white.
	c = mix(c, c * 1.6 + 0.08, blur * 0.5);
	float edge = smoothstep(0.25, 0.75, length(uv - 0.5));
	c += vec3(0.85, 0.95, 1.0) * edge * blur * 0.35;
	c = mix(c, vec3(1.0, 0.99, 0.96), white);
	COLOR = vec4(c, 1.0);
}";
}
