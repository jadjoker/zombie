using Godot;

/// <summary>
/// A bag jelly over your head (issue #62): a light crinkled-plastic edge round the view, milky with creases and glints
/// that bend the picture a little, the middle left clear so you can still see to fight. Fades in as the bag fills with
/// gas and out when it pops. Drawn over the world but under the HUD. Shown for a couple of frames at start so the shader
/// is compiled before the first wrap.
/// </summary>
public partial class BagCrinkle : ColorRect
{
	ShaderMaterial material;
	int warm = 3;
	float amount;

	/// <summary> Tests: how strong it is now (0 to 1). </summary>
	public static float Shown;

	public static BagCrinkle Create()
	{
		var c = new BagCrinkle { Name = "Bag Crinkle", MouseFilter = MouseFilterEnum.Ignore, Color = Colors.White };
		c.SetAnchorsPreset( LayoutPreset.FullRect );
		return c;
	}

	public override void _Ready()
	{
		material = new ShaderMaterial { Shader = ShaderPrep.Shared( Code ) };
		material.SetShaderParameter( "amount", 0f );
		Material = material;
	}

	public override void _ExitTree() => Shown = 0f;

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		var bag = DevFlags.HideHud || PlayerSurvivor.LocalDead ? null : BagJelly.WrappingLocal;
		var want = bag is null ? 0f : 0.35f + 0.65f * bag.Fill;
		amount = MathX.Lerp( amount, want, 1f - MathF.Exp( -(want > amount ? 5f : 9f) * dt ) );
		if ( amount < 0.01f && want <= 0f ) amount = 0f;
		Shown = amount;
		if ( warm > 0 ) { warm--; Visible = true; material.SetShaderParameter( "amount", 0f ); return; }
		Visible = amount > 0.001f;
		if ( !Visible ) return;
		material.SetShaderParameter( "amount", amount );
	}

	const string Code = @"
shader_type canvas_item;
uniform sampler2D screen : hint_screen_texture, filter_linear;
uniform float amount = 0.0;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
void fragment() {
	vec2 uv = SCREEN_UV;
	float aspect = SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
	vec2 c = (uv - 0.5) * vec2(aspect, 1.0);
	// Only the edge: clear in the middle, the plastic coming in from the sides.
	float edge = smoothstep(0.38, 0.85, length(c) + (noise(uv * 5.0) - 0.5) * 0.12) * amount;
	// Creases: sharp ridges of folded plastic, bending the picture a little.
	float n1 = noise(uv * vec2(9.0, 7.0));
	float n2 = noise(uv * vec2(17.0, 21.0) + 3.1);
	float crease = pow(1.0 - abs(n1 * 2.0 - 1.0), 6.0) * 0.7 + pow(1.0 - abs(n2 * 2.0 - 1.0), 8.0) * 0.5;
	vec2 bend = vec2(n1 - 0.5, n2 - 0.5) * 0.02 * edge;
	vec3 col = texture(screen, uv + bend).rgb;
	// Milky film, brighter along the creases, with small glints.
	col = mix(col, vec3(0.86, 0.9, 0.93), edge * 0.32);
	col += vec3(0.9, 0.95, 1.0) * crease * edge * 0.28;
	col += vec3(1.0) * step(0.985, noise(uv * 60.0)) * edge * 0.25;
	COLOR = vec4(col, 1.0);
}";
}
