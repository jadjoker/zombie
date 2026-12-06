using Godot;

/// <summary>
/// The bag jelly's looks (issue #62): a milky see-through crumpled plastic bag puffed into a jellyfish's bell, a
/// Squilien's classic alien eyes stuck on the plastic itself (nothing inside), a ring of freaky little teeth round the opening at the bottom,
/// and its two handles (and a couple of torn strips) hanging under it, swaying like tentacles. It pulses as it swims;
/// round a robot's head it swells up full of gas. Popped, it bursts into a few flapping scraps of plastic.
/// </summary>
public partial class BagJelly
{
	static readonly Color GooColour = new( 0.55f, 0.85f, 0.75f );
	static readonly StandardMaterial3D Plastic = new()
	{
		AlbedoColor = new Color( 0.93f, 0.96f, 0.98f, 0.34f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.22f, Metallic = 0.05f,
		RimEnabled = true, Rim = 0.6f, RimTint = 0.4f,
	};
	static readonly StandardMaterial3D Handle = new()
	{
		AlbedoColor = new Color( 0.9f, 0.94f, 0.97f, 0.6f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.3f,
	};
	static readonly StandardMaterial3D Tooth = new() { AlbedoColor = new Color( 0.93f, 0.9f, 0.74f ), Roughness = 0.35f };
	static readonly StandardMaterial3D Gum = new() { AlbedoColor = new Color( 0.45f, 0.12f, 0.2f ), Roughness = 0.6f };
	static readonly StandardMaterial3D EyeBlack = new()
	{
		AlbedoColor = new Color( 0.01f, 0.01f, 0.015f ), Roughness = 0.06f, ClearcoatEnabled = true, Clearcoat = 1f, ClearcoatRoughness = 0.04f, Metallic = 0.2f,
	};
	static readonly StandardMaterial3D EyeRimGlow = Sculpt.Glow( new Color( 0.3f, 1f, 0.35f ), 1.3f );
	const int Teeth = 14, HandleBits = 6;

	/// <summary> What it bursts into: alien goo (the bag's scraps are <see cref="BagScrap"/>s). </summary>
	public override GibRecipe Gibs => GibRecipes.Jelly( new Color( 0.42f, 0.55f, 0.5f ), new Color( 0.2f, 0.28f, 0.26f ), GooColour, false );

	/// <summary> The body (scaled as it pulses and swells: its hit sphere is on it) and the bell under it. </summary>
	Node3D body, bell;
	readonly List<(Node3D Joint, float Side, int Step)> strands = new();
	float swell = 1f, swellVel;

	void Build()
	{
		body = new Node3D { Name = "Body" };
		AddChild( body );
		bell = new Node3D { Name = "Bell" };
		body.AddChild( bell );
		// The bag: a wrinkled dome cinched into the gum ring, open underneath (the mouth). Nothing inside: the bag is the face.
		var mouthY = -Radius * 0.86f;
		SmoothKit.Put( bell, SmoothKit.Cached( "bagjelly_bag", () => BagMesh( mouthY ) ), Plastic, "Bag" ).CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

		// The eyes: the classic alien eyes stuck on the crinkled plastic itself, on the front of the dome, facing out.
		var blinker = Blinker.Add( this );
		foreach ( var side in new[] { -1f, 1f } )
		{
			const float Phi = 1.2f, Around = 0.42f;
			var at = BagAt( Phi, side * Around, mouthY, true );
			var gaze = (BagAt( Phi, side * Around, mouthY, false ) - BagCentre( mouthY )).Normalized();
			var eye = new Node3D { Name = "Alien Eye", Position = at + gaze * 0.004f };
			bell.AddChild( eye );
			var x = Vector3.Up.Cross( gaze ).Normalized();
			var y = gaze.Cross( x ).Normalized();
			eye.Basis = new Basis( x, y, gaze ) * new Basis( Vector3.Back, side * MathX.Rad( 36f ) );
			var rim = Sculpt.Blob( eye, new Vector3( 0f, 0f, 0.004f ), new Vector3( 0.12f, 0.2f, 0.03f ), EyeRimGlow, name: "Eye Rim" );
			var black = Sculpt.Blob( eye, new Vector3( 0f, 0f, 0.008f ), new Vector3( 0.11f, 0.187f, 0.032f ), EyeBlack, name: "Eye" );
			blinker.Eye( rim, black );
		}

		// Teeth: a ring of little fangs round the opening, pointing down and in, on a dark gum.
		var gum = new MeshInstance3D
		{
			Name = "Gum", MaterialOverride = Gum, Position = new Vector3( 0f, mouthY, 0f ),
			Mesh = new TorusMesh { InnerRadius = Radius * 0.62f, OuterRadius = Radius * 0.74f, Rings = 18, RingSegments = 6 },
		};
		bell.AddChild( gum );
		var fang = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.022f, Height = 0.085f, RadialSegments = 5, Rings = 1 };
		for ( var i = 0; i < Teeth; i++ )
		{
			var a = i * MathF.Tau / Teeth;
			var out_ = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) );
			var at = out_ * Radius * 0.66f + Vector3.Up * mouthY;
			var point = (Vector3.Down * 0.8f - out_ * 0.6f).Normalized() * (i % 2 == 0 ? 1f : 0.8f);
			var t = new MeshInstance3D { Name = "Tooth", Mesh = fang, MaterialOverride = Tooth, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			bell.AddChild( t );
			t.Position = at + point.Normalized() * 0.03f;
			t.Basis = new Basis( new Quaternion( Vector3.Up, point.Normalized() ) ) * Basis.FromScale( Vector3.One * (i % 2 == 0 ? 1f : 0.75f) );
		}

		// The handles (left and right) and two torn strips: chains of short joints hanging from the rim, like tentacles.
		var hangs = new (float Angle, float Width, float Length)[] { (0f, 0.05f, 0.11f), (MathF.PI, 0.05f, 0.11f), (MathF.PI * 0.5f, 0.025f, 0.08f), (MathF.PI * 1.5f, 0.025f, 0.09f) };
		for ( var h = 0; h < hangs.Length; h++ )
		{
			var (angle, width, step) = hangs[h];
			var root = new Vector3( MathF.Cos( angle ), 0f, MathF.Sin( angle ) ) * Radius * 0.7f + Vector3.Up * (mouthY - 0.02f);
			Node3D parent = bell;
			var at = root;
			for ( var k = 0; k < HandleBits; k++ )
			{
				var joint = Sculpt.Joint( parent, at, "Handle Joint" );
				var w = width * (1f - 0.08f * k);
				var strip = new MeshInstance3D
				{
					Name = "Handle", MaterialOverride = Handle, Position = Vector3.Down * step * 0.5f,
					Mesh = new BoxMesh { Size = new Vector3( w, step * 1.05f, 0.006f ) }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				};
				joint.AddChild( strip );
				strip.Basis = new Basis( Vector3.Up, angle );
				strands.Add( (joint, h, k) );
				parent = joint;
				at = Vector3.Down * step;
			}
		}

		// What can be shot: the bag (0).
		var core = CreaturePart.Create( this, 0, "Bag Jelly", Radius * 1.05f );
		body.AddChild( core );
	}

	/// <summary>
	/// The bag's dome: an egg of plastic from the top down to the gum ring (its rim sits on the ring, 0.68 R out, so the
	/// bottom is open), crumpled with creases and pleats that bunch where it is cinched. No cap: the mouth is open.
	/// </summary>
	const float BagRimOut = 0.7f, BagTall = 0.95f;
	static float BagEnd => MathF.PI - MathF.Asin( BagRimOut );
	static Vector3 BagCentre( float mouthY ) => new( 0f, mouthY - MathF.Cos( BagEnd ) * Radius * BagTall, 0f );

	/// <summary> A point on the bag: `phi` down from the top (0 to BagEnd at the ring), `a` round from the front (-Z). </summary>
	static Vector3 BagAt( float phi, float a, float mouthY, bool wrinkled )
	{
		var end = BagEnd;
		// Creases across the dome, finer pleats round the rim, none at the very top (one point there).
		var crease = 0.05f * MathF.Sin( 7f * a + 2.1f * MathF.Sin( 3f * phi ) ) + 0.03f * MathF.Sin( 11f * a - 4f * phi + 1.7f )
			+ 0.04f * MathF.Sin( 3f * a + 0.5f ) * MathF.Sin( 5f * phi ) + 0.025f * MathF.Sin( 17f * a + 9f * phi );
		var pleat = 0.03f * MathF.Sin( 14f * a );
		var rim = Ease( (phi - end * 0.8f) / (end * 0.2f) );
		var d = wrinkled ? (crease * (1f - 0.7f * rim) + pleat * rim) * Ease( phi / 0.6f ) : 0f;
		var p = new Vector3( MathF.Sin( a ) * MathF.Sin( phi ) * Radius, MathF.Cos( phi ) * Radius * BagTall, -MathF.Cos( a ) * MathF.Sin( phi ) * Radius );
		return BagCentre( mouthY ) + p * (1f + d);
	}

	static ArrayMesh BagMesh( float mouthY )
	{
		const int Rows = 20, Sides = 44;
		var end = BagEnd;
		Vector3 At( int r, int k ) => BagAt( r / (float)Rows * end, k % Sides / (float)Sides * MathF.Tau, mouthY, true );
		var st = new SurfaceTool();
		st.Begin( Mesh.PrimitiveType.Triangles );
		for ( var r = 0; r < Rows; r++ )
			for ( var k = 0; k < Sides; k++ )
				// Rows go downward: wound clockwise seen from outside (as SmoothKit.Loft).
				// No UVs (plain plastic), so Index() welds the seam and the top point and the normals stay smooth there.
				foreach ( var (rr, kk) in new[] { (r, k), (r + 1, k), (r + 1, k + 1), (r, k), (r + 1, k + 1), (r, k + 1) } )
					st.AddVertex( At( rr, kk ) );
		st.Index();
		st.GenerateNormals();
		return st.Commit();
	}

	static float Ease( float x ) => SmoothKit.Ease( x );

	void Pose( float dt )
	{
		var now = (float)Clock.Now;
		// Drifting it pulses (a quick squeeze, a slow refill); round a head it swells full of gas.
		var beat = ((now + phase) * MathF.Tau / PulseEvery) % MathF.Tau;
		var squeeze = act == Act.Wrap ? 0f : MathF.Max( 0f, MathF.Sin( beat ) ) * 0.16f;
		var want = act == Act.Wrap ? 1.15f + (Inflate - 1.15f) * SmoothKit.Ease( Fill ) : 1f;
		want += MathF.Max( 0f, 1f - (float)sinceHit / 0.15f ) * 0.08f;
		SmoothKit.Spring( ref swell, ref swellVel, want, 3f, 0.6f, dt );
		swell = MathF.Max( 0.7f, swell );
		body.Scale = Vector3.One * swell;
		bell.Scale = new Vector3( 1f - squeeze, 1f + squeeze * 0.8f, 1f - squeeze );
		// Round a head the bag sits over it: its opening at the neck.
		bell.Position = act == Act.Wrap ? Vector3.Up * Radius * 0.15f : Vector3.Zero;
		// The handles and strips trail and sway, more as it pulses.
		var swing = act == Act.Wrap ? 0.35f : 0.22f + squeeze * 1.2f;
		foreach ( var (joint, side, step) in strands )
		{
			var t = now * 2.2f + phase + side * 1.3f - step * 0.55f;
			joint.Basis = new Basis( Vector3.Right, MathF.Sin( t ) * swing * 0.5f ) * new Basis( Vector3.Forward, MathF.Cos( t * 0.8f ) * swing * 0.4f );
		}
	}
}

/// <summary> A scrap of a popped bag jelly: a flapping bit of plastic that drifts off, sinks a little and fades. </summary>
public partial class BagScrap : MeshInstance3D
{
	Vector3 velocity, spin;
	float age, life;
	static StandardMaterial3D paint;

	public static void Burst( Node3D scene, Vector3 at, float size, int count )
	{
		paint ??= new StandardMaterial3D
		{
			AlbedoColor = new Color( 0.93f, 0.96f, 0.98f, 0.45f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.25f,
		};
		for ( var i = 0; i < count; i++ )
		{
			var s = new BagScrap
			{
				Name = "Bag Scrap", MaterialOverride = paint, CastShadow = ShadowCastingSetting.Off,
				Mesh = new QuadMesh { Size = new Vector2( Rng.Float( 0.1f, 0.22f ), Rng.Float( 0.08f, 0.18f ) ) * (size / BagJelly.Radius) },
				velocity = Rng.OnSphere() * Rng.Float( 1.5f, 3.5f ), spin = Rng.OnSphere() * Rng.Float( 4f, 9f ), life = Rng.Float( 1.6f, 2.6f ),
				TopLevel = true,
			};
			scene.AddChild( s );
			s.GlobalPosition = at + Rng.InSphere( size * 0.6f );
		}
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		age += dt;
		if ( age > life ) { QueueFree(); return; }
		velocity = velocity.Lerp( Vector3.Down * 0.3f, 1f - MathF.Exp( -2.5f * dt ) );
		GlobalPosition += velocity * dt;
		if ( spin.LengthSquared() > 1e-4f ) GlobalBasis = GlobalBasis.Rotated( spin.Normalized(), spin.Length() * dt ).Orthonormalized();
		Scale = Vector3.One * MathX.Clamp( (life - age) / 0.5f, 0.01f, 1f );
	}
}
