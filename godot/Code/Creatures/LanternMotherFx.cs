using Godot;

/// <summary>
/// One of the Lantern Mother's Hook Volley hooks: a barbed bone claw on a pale gut line out of her mouth. It flies out to
/// <see cref="Range"/>; a player it passes is hooked and reeled to her mouth for a bite, unless the line is shot through
/// (<see cref="LineHealth"/>, the hook is her part 9) or she loses <see cref="LanternMother.HookBreakShare"/> of her health
/// first. Empty, it comes back. A joiner's copies (`harmless`) only fly.
/// </summary>
public partial class MotherHook : Node3D
{
	public const float Speed = 24f, Range = 24f, ReelSpeed = 4.5f, CatchRadius = 0.9f, HookDamage = 8f;
	public float LineHealth = 60f;

	enum State { Out, Reel, Back, Done }
	State state = State.Out;
	LanternMother mother;
	Vector3 dir;
	float travelled, caughtHealth;
	bool harmless;
	PlayerSurvivor caught;
	MeshInstance3D line;

	public bool Finished => state == State.Done;
	public bool Reeling => state == State.Reel;
	public PlayerSurvivor Caught => caught;

	public static MotherHook Fire( LanternMother mother, Vector3 from, Vector3 dir, bool harmless )
	{
		var h = new MotherHook { Name = "Mother Hook", mother = mother, dir = dir.Normalized(), harmless = harmless };
		mother.GetTree().CurrentScene.AddChild( h );
		h.GlobalPosition = from;
		h.Build();
		return h;
	}

	void Build()
	{
		var bone = Sculpt.Paint( new Color( 0.85f, 0.82f, 0.72f ), 0.35f );
		var tip = Sculpt.Glow( LanternMother.LureColour, 2f );
		var claws = new Node3D { Name = "Claws", Scale = Vector3.One * 2f };
		AddChild( claws );
		Sculpt.Limb( claws, new Vector3( 0f, 0f, 0.28f ), new Vector3( 0f, 0f, -0.08f ), 0.045f, 0.035f, bone, "Shank" );
		for ( var k = 0; k < 3; k++ )
		{
			var around = new Basis( Vector3.Forward, k * MathF.Tau / 3f );
			var b = around * new Vector3( 0f, 0.13f, -0.2f );
			var c = around * new Vector3( 0f, 0.2f, -0.12f );
			var d = around * new Vector3( 0f, 0.15f, 0.02f );
			Sculpt.Limb( claws, around * new Vector3( 0f, 0f, -0.06f ), b, 0.035f, 0.03f, bone, "Claw" );
			Sculpt.Limb( claws, b, c, 0.03f, 0.022f, bone, "Claw" );
			Sculpt.Cone( claws, c, d, 0.022f, tip, 6, "Barb" );
		}
		var part = CreaturePart.Create( mother, 9, "Mother Hook", 0.5f );
		AddChild( part );
		line = new MeshInstance3D
		{
			Name = "Hook Line", TopLevel = true, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.04f, Height = 1f, RadialSegments = 6, Rings = 1 },
			MaterialOverride = Sculpt.Paint( new Color( 0.9f, 0.85f, 0.75f ), 0.4f ),
		};
		AddChild( line );
		GlobalBasis = Shapes.LookAt( dir );
	}

	public override void _Process( double delta )
	{
		var dt = MathF.Min( (float)delta, 0.1f );
		if ( mother is null || !IsInstanceValid( mother ) ) { Release(); QueueFree(); return; }
		var mouth = mother.MouthAt;
		switch ( state )
		{
			case State.Out:
			{
				var step = Speed * dt;
				var next = GlobalPosition + dir * step;
				var wall = Trace.Ray( this, GlobalPosition, next, Layers.World );
				GlobalPosition = wall.Hit ? wall.HitPosition : next;
				travelled += step;
				if ( !harmless && !mother.IsDead )
					foreach ( var p in PlayerSurvivor.All )
					{
						if ( !p.IsAlive || p.Controller is not { } c || c.Scripted ) continue;
						var chest = p.RealPosition + Vector3.Up * 1.1f;
						if ( chest.DistanceTo( GlobalPosition ) > CatchRadius ) continue;
						caught = p;
						c.Scripted = true;
						c.Velocity = Vector3.Zero;
						caughtHealth = mother.HealthNow;
						state = State.Reel;
						LanternMother.HookCatches++;
						p.Health?.OnDamage( new DamageInfo { Damage = HookDamage, Attacker = mother, Position = chest, Origin = mouth } );
						p.Juice?.Shake( 0.6f );
						Sfx.Play( "trident_flesh", chest, 1f, 0.7f );
						break;
					}
				if ( state == State.Out && (wall.Hit || travelled >= Range) ) state = State.Back;
				break;
			}
			case State.Reel:
			{
				var c = caught?.Controller;
				if ( c is null || !IsInstanceValid( c ) || !caught.IsAlive || mother.IsDead || mother.HealthNow < mother.HookBreakAt( caughtHealth ) ) { Snap(); break; }
				var chest = c.GlobalPosition + Vector3.Up * 1.1f;
				var next = chest.MoveToward( mouth, ReelSpeed * dt );
				var feet = next - Vector3.Up * 1.1f;
				feet.Y = MathF.Max( feet.Y, SeaTerrain.HeightAt( feet.X, feet.Z ) );
				c.GlobalPosition = feet;
				c.Velocity = Vector3.Zero;
				c.ResetPhysicsInterpolation();
				GlobalPosition = feet + Vector3.Up * 1.1f;
				if ( next.DistanceTo( mouth ) < 2.6f )
				{
					var victim = caught;
					Release();
					mother.HookBite( victim );
					state = State.Back;
				}
				break;
			}
			case State.Back:
				GlobalPosition = GlobalPosition.MoveToward( mouth, Speed * 1.3f * dt );
				if ( GlobalPosition.DistanceTo( mouth ) < 0.6f ) { state = State.Done; QueueFree(); return; }
				break;
		}
		var along = GlobalPosition - mouth;
		if ( along.Length() > 0.1f && GlobalPosition.Y > -100f )
		{
			GlobalBasis = Shapes.LookAt( -along.Normalized() );
			line.Visible = true;
			line.GlobalTransform = new Transform3D( Shapes.LookAt( along ) * new Basis( Vector3.Right, MathF.PI / 2f ) * Basis.FromScale( new Vector3( 1f, along.Length(), 1f ) ), mouth + along * 0.5f );
		}
		else line.Visible = false;
	}

	/// <summary> A shot on the hook or its line. </summary>
	public void Shot( float damage )
	{
		LineHealth -= damage;
		if ( LineHealth <= 0f ) Snap();
	}

	/// <summary> The line breaks: whoever it held goes free and the claw falls away. </summary>
	public void Snap()
	{
		if ( state == State.Done ) return;
		if ( state == State.Reel ) LanternMother.HookSnaps++;
		Release();
		state = State.Done;
		Sfx.Play( "bubble_pop", GlobalPosition, 0.9f, 0.6f );
		GibKit.Chips( GibRecipes.CaveRock(), GlobalPosition, Vector3.Up, dir, 0.08f, 2, 0.4f );
		QueueFree();
	}

	void Release()
	{
		if ( caught?.Controller is { } c && IsInstanceValid( c ) ) c.Scripted = false;
		caught = null;
	}

	public override void _ExitTree() => Release();
}
