using Godot;

/// <summary> --shaderlag (a window): what one new shader costs: made here, or on a worker thread; and drawn after. </summary>
public partial class AutoTest
{
	async Task ShaderLagTest()
	{
		DisplayServer.WindowSetVsyncMode( DisplayServer.VSyncMode.Disabled );
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		await Wait( 4f );
		string Code( string tag ) => "shader_type spatial;\n// " + tag + "\nuniform float a = " + Rng.Float( 0.1f, 0.9f ).ToString( System.Globalization.CultureInfo.InvariantCulture ) + ";\nvoid fragment() { ALBEDO = vec3(fract(UV.x * " + Rng.Float( 1f, 900f ).ToString( "0.0000", System.Globalization.CultureInfo.InvariantCulture ) + "), a, 0.2); ROUGHNESS = 0.4; }";
		async Task<(double worst, int frames)> Until( Func<bool> done, double least )
		{
			var t0 = Time.GetTicksUsec(); var last = t0; var worst = 0.0; var n = 0;
			while ( !done() || (Time.GetTicksUsec() - t0) / 1e6 < least )
			{
				await ToSignal( GetTree(), SceneTree.SignalName.ProcessFrame );
				var now = Time.GetTicksUsec(); worst = Math.Max( worst, (now - last) / 1000.0 ); last = now; n++;
				if ( (now - t0) / 1e6 > 60 ) break;
			}
			return (worst, n);
		}
		MeshInstance3D Put( Material m )
		{
			var node = new MeshInstance3D { Mesh = new SphereMesh(), MaterialOverride = m };
			GetTree().CurrentScene.AddChild( node );
			node.GlobalPosition = player.Camera.GlobalPosition - player.Camera.GlobalBasis.Z * 3f;
			return node;
		}
		foreach ( var how in new[] { "main", "worker", "main", "worker" } )
		{
			Shader made = null;
			var code = Code( how );
			var t0 = Time.GetTicksUsec();
			double makeMs = 0;
			void Make() { var s0 = Time.GetTicksUsec(); var s = new Shader { Code = code }; s.GetRid(); makeMs = (Time.GetTicksUsec() - s0) / 1000.0; made = s; }
			if ( how == "main" ) Make();
			else { var thread = new System.Threading.Thread( Make ) { IsBackground = true }; thread.Start(); }
			var make = await Until( () => made is not null, 1.0 );
			var node = Put( new ShaderMaterial { Shader = made } );
			var draw = await Until( () => true, 2.0 );
			GD.Print( $"[autotest] shaderlag {how}: making took {makeMs:0} ms, worst frame while made {make.worst:0} ms ({make.frames} frames); worst frame when first drawn {draw.worst:0} ms" );
			node.QueueFree();
		}
		// The plain materials' shaders are made the same way, one per mix of features.
		var std = Put( new StandardMaterial3D { RimEnabled = true, ClearcoatEnabled = true, ProximityFadeEnabled = true, GrowAmount = 0.01f, Grow = true, Transparency = BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass } );
		var d = await Until( () => true, 2.0 );
		GD.Print( $"[autotest] shaderlag a new StandardMaterial mix: worst frame {d.worst:0} ms" );
		std.QueueFree();
		Finish();
	}
}
