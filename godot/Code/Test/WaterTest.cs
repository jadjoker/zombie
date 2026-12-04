using Godot;

/// <summary>
/// --water (--shots in a window): the sky from the sea floor (looking up, ahead, behind, aside), then the sea's surface
/// from the dock, at the level's own light and at noon: out over the
/// open water, down past the stilts (no outlines under the surface), and low over the swell. Also checks the CPU
/// swell (<see cref="WaterWaves.Height"/>, what floaters ride) stays under the pier's deck and moves.
/// </summary>
public partial class AutoTest
{
	async Task WaterTest()
	{
		await Wait( 1.5f );
		var dock = DockHouse.Current;
		Check( dock is not null, "no dock" );
		if ( dock is null ) { Finish(); return; }
		// The swell: never over 18 inches (the deck), and it moves.
		float top = 0f, moved = 0f;
		for ( var i = 0; i < 400; i++ )
		{
			var at = new Vector3( (i % 20) * 3.1f, 0f, (i / 20) * 2.7f );
			var h = WaterWaves.Height( at, i * 0.37f );
			top = MathF.Max( top, MathF.Abs( h ) );
			moved = MathF.Max( moved, MathF.Abs( h - WaterWaves.Height( at, i * 0.37f + 1.5f ) ) );
		}
		GD.Print( $"[autotest] water: swell up to {top / U.In:0.0} in, moves {moved / U.In:0.0} in over 1.5 s" );
		Check( top < 18f * U.In, "the swell reaches the pier's deck" );
		Check( moved > 2f * U.In, "the swell does not move" );
		if ( shots is null ) { Finish(); return; }
		var cam = new Camera3D { Name = "Water Camera", Fov = 70f };
		AddChild( cam );
		cam.MakeCurrent();
		var deck = U.Sbox( dock.Origin.X, dock.Origin.Y, dock.SurfaceHeight );
		var sun = GetTree().Root.FindChildren( "*", "DirectionalLight3D", true, false ).OfType<DirectionalLight3D>().FirstOrDefault();
		var views = new (string Name, Vector3 Eye, Vector3 Look)[]
		{
			("out", deck + new Vector3( -4f, 2.6f, 10f ), deck + new Vector3( -30f, -2f, 40f )),
			("stilts", deck + new Vector3( 6f, 1.6f, 8f ), deck + new Vector3( 0f, -1f, 0f )),
			("low", deck + new Vector3( 14f, 0.7f, 14f ), deck + new Vector3( 40f, 0f, 22f )),
		};
		// Underwater: the sky from the sea floor (the surface window overhead, far ridges, the deep).
		var floor = new Vector3( -6f, SeaTerrain.HeightAt( -6f, 10f ) + 2f, 10f );
		foreach ( var (name, look) in new[] { ("up", new Vector3( 4f, 12f, 6f )), ("ahead", new Vector3( 30f, 2f, 4f )), ("behind", new Vector3( -30f, 3f, -20f )), ("side", new Vector3( 8f, 1f, 30f )) } )
		{
			cam.GlobalPosition = floor;
			cam.LookAt( floor + look, Vector3.Up );
			await Wait( 0.6f );
			await Shot( $"water_under_{name}" );
		}
		for ( var pass = 0; pass < 2; pass++ )
		{
			if ( pass == 1 && sun is not null )
			{
				var forward = -sun.GlobalBasis.Z;
				var yaw = MathX.Deg( MathF.Atan2( -forward.X, -forward.Z ) );
				sun.GlobalBasis = new Angles( 60f, yaw, 0f ).ToBasis();
				sun.LightColor = new Color( 1f, 0.97f, 0.92f );
				sun.LightEnergy = 3f;
			}
			foreach ( var (name, eye, look) in views )
			{
				cam.GlobalPosition = eye;
				cam.LookAt( look, Vector3.Up );
				await Wait( 0.5f );
				await Shot( $"water_{name}_{(pass == 0 ? "level" : "noon")}" );
			}
		}
		Finish();
	}
}
