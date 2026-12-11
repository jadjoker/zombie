using Godot;

/// <summary>
/// The sky over the dock (user's ask: a well made skybox): swaps the level's murk-only procedural sky for
/// night_sky.gdshader (stars, a galaxy band, an aurora, a ringed gas giant, a moon at the level's light), which draws the
/// same murk gradient when the camera is underwater. Above the surface the depth fog stops painting over the sky.
/// </summary>
public partial class NightSky : Node
{
	static readonly Shader Code = GD.Load<Shader>( "res://assets/shaders/night_sky.gdshader" );
	/// <summary> How much the haze still covers the sky from above the water (the level's fog paints it all, underwater). </summary>
	const float AirFog = 0.1f;
	/// <summary> And from underwater: enough fog that the far murk still swallows the sky, little enough that the surface window and the far ridges show. </summary>
	const float UnderFog = 0.55f;
	Godot.Environment env;
	ShaderMaterial mat;
	float surface, underwaterFog;
	static readonly Vector3 PlanetHome = new( -0.78f, 0.19f, 0.58f );
	/// <summary> The dock's sky, while there is one. </summary>
	public static NightSky Current { get; private set; }

	/// <summary> Puts the gas giant along `dir` (the title screen frames it above the dock), or back where it lives (null). </summary>
	public void Frame( Vector3? dir ) => mat?.SetShaderParameter( "planet_dir", dir ?? PlanetHome );

	public override void _EnterTree() => Current = this;
	public override void _ExitTree() { if ( Current == this ) Current = null; }

	public static NightSky Add( Node parent, float surfaceY )
	{
		var sky = new NightSky { Name = "Night Sky", surface = surfaceY };
		parent.AddChild( sky );
		return sky;
	}

	public override void _Ready()
	{
		env = GetTree().Root.FindChildren( "*", "WorldEnvironment", true, false ).OfType<WorldEnvironment>().FirstOrDefault()?.Environment;
		if ( env is null ) { SetProcess( false ); return; }
		mat = new ShaderMaterial { Shader = Code };
		if ( env.Sky?.SkyMaterial is ProceduralSkyMaterial old )
		{
			mat.SetShaderParameter( "murk_top", old.SkyTopColor );
			mat.SetShaderParameter( "murk_horizon", old.SkyHorizonColor );
			mat.SetShaderParameter( "murk_ground", old.GroundHorizonColor );
			mat.SetShaderParameter( "murk_bottom", old.GroundBottomColor );
			mat.SetShaderParameter( "murk_curve", old.SkyCurve );
		}
		mat.SetShaderParameter( "surface_y", surface );
		if ( env.FogEnabled ) mat.SetShaderParameter( "haze", env.FogLightColor );
		env.Sky = new Sky { SkyMaterial = mat, RadianceSize = Sky.RadianceSizeEnum.Size128 };
		underwaterFog = MathF.Min( env.FogSkyAffect, UnderFog );
	}

	public override void _Process( double delta )
	{
		var camera = GetViewport().GetCamera3D();
		if ( camera is null ) return;
		var fog = camera.GlobalPosition.Y > surface ? AirFog : underwaterFog;
		if ( env.FogSkyAffect != fog ) env.FogSkyAffect = fog;
	}
}
