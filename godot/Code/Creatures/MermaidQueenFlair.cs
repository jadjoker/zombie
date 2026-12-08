using Godot;

/// <summary>
/// The Mermaid Queen's effects for every move in every phase (user's ask 12/8: all her moves go hard), on every copy of
/// the game: sparkles spiralling into her throat as she winds up a song and pink bubbles pouring out as she sings; light
/// streaming into the sceptre's pearl as the storm gathers and a flash with each throw; spray off her fluke as the riptide
/// goes; whirlpools opening where her guard will rise; light drawn into her eyes for a gaze; her crown cracking and
/// bursting out bigger in a spray of crystal when she ascends or is crowned; dizzy sparks when stunned; green sparks off
/// the Empress's crown. Run after <see cref="Animate"/>, so it can push her light past what the pose set.
/// </summary>
public partial class MermaidQueen
{
	Act flairAct = Act.Arrive;
	float flairA, flare;
	bool flairDone;

	static readonly Color SongPink = new( 1f, 0.45f, 0.85f, 0.85f );
	static readonly Color SparkGreen = new( 0.45f, 1f, 0.55f, 0.85f );
	static readonly Color CrystalLight = new( 0.75f, 0.55f, 1f, 0.85f );

	void Flair( float dt )
	{
		if ( act == Act.Dead || chest is null ) return;
		var a = (float)sinceAct;
		if ( act != flairAct ) { flairAct = act; flairDone = false; flairA = 0f; }
		bool Crossed( float at ) => flairA < at && a >= at;
		var throatAt = HeadAt + Forward * 0.7f;
		switch ( act )
		{
			case Act.Song:
				if ( a < SongWindUp ) Inward( throatAt, 2.5f, SongPink, 0.6f );
				else Pour( throatAt, SongPink, 0.7f );
				break;
			case Act.SwanSong:
				if ( a < SwanWindUp ) Inward( throatAt, 3.5f, SongPink, 1f );
				else
				{
					Pour( throatAt, SongPink, 1f );
					if ( Rng.Float() < 0.3f ) WaterBubble.Create( throatAt + Rng.InSphere( 0.6f ), Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 0.5f, 1f ) );
				}
				break;
			case Act.Pearls:
				if ( a < 1.2f ) Inward( OrbAt, 3f, CrystalLight, 0.8f );
				if ( a >= 1.2f && (float)sinceThrow < dt + 0.001f ) { Burst( OrbAt, CrystalLight, 8, 4f ); flare = MathF.Max( flare, 2.5f ); }
				break;
			case Act.Riptide:
				if ( Crossed( 0.9f ) && tail.Count > 0 && IsInstanceValid( tail[^1] ) )
				{
					var fluke = tail[^1].GlobalPosition;
					Burst( fluke, new Color( 0.8f, 0.95f, 1f, 0.8f ), 18, 7f );
					for ( var i = 0; i < 24; i++ ) WaterBubble.Create( fluke + Rng.InSphere( 1.5f ), Rng.Float( 0.3f, 0.8f ), 0f, Rng.Float( 0.5f, 1f ) );
				}
				break;
			case Act.Guard:
				if ( !flairDone && a > 0.05f )
				{
					flairDone = true;
					// The whirlpools open where the guard will rise (the spots CallGuard picks).
					var count = Math.Min( GuardCount + (Ascended ? 1 : 0), 3 );
					for ( var i = 0; i < count; i++ )
					{
						var ang = MathF.Atan2( Forward.Z, Forward.X ) + (i - (count - 1) * 0.5f) * 1.1f;
						var at = Sculpt.InBounds( GlobalPosition + new Vector3( MathF.Cos( ang ), 0f, MathF.Sin( ang ) ) * 5f );
						at = at with { Y = Sculpt.FloorBelow( this, at + Vector3.Up * 20f, 60f ) };
						PoseidonVortex.Whirl( null, at, 0.9f, 2.4f );
					}
				}
				if ( a < 1.4f ) Inward( OrbAt, 2f, CrystalLight, 0.5f );
				if ( Crossed( 1.4f ) ) { Burst( OrbAt, CrystalLight, 14, 6f ); flare = MathF.Max( flare, 4f ); }
				break;
			case Act.Gaze:
				if ( a < GazeCharge ) Inward( EyesAt, 2.2f, SparkGreen, 0.7f );
				if ( Crossed( GazeCharge ) ) Burst( EyesAt, SparkGreen, 12, 5f );
				break;
			case Act.Eclipse:
				if ( a < EclipseCharge ) Inward( EyesAt, 3f, SparkGreen, 1f );
				if ( Crossed( EclipseCharge ) ) { Burst( EyesAt, SparkGreen, 20, 7f ); flare = MathF.Max( flare, 5f ); }
				break;
			case Act.Ascend:
				if ( a < 1.2f ) Inward( chest.GlobalPosition, 4f, CrystalLight, 1f );
				if ( Crossed( 1.2f ) ) { CrownShards( 12 ); flare = 9f; }
				break;
			case Act.Coronation:
				if ( a < CrownAt )
				{
					Inward( chest.GlobalPosition, 5f, SparkGreen, 1.3f );
					// A column of bubbles boiling up round her.
					if ( Rng.Float() < 0.6f ) WaterBubble.Create( GlobalPosition + Rng.OnSphere().Flat() * Rng.Float( 2f, 4f ) + Vector3.Down * Rng.Float( 0f, 6f ), Rng.Float( 0.3f, 0.8f ), 0f, Rng.Float( 0.6f, 1.2f ) );
				}
				if ( Crossed( CrownAt ) )
				{
					CrownShards( 20 );
					flare = 14f;
					for ( var i = 0; i < 40; i++ )
					{
						var ang = i / 40f * MathF.Tau;
						GpuFx.SandPuff( HeadAt, new Vector3( MathF.Cos( ang ), Rng.Float( -0.2f, 0.4f ), MathF.Sin( ang ) ) * Rng.Float( 6f, 10f ), i % 2 == 0 ? SparkGreen : CrystalLight, Rng.Float( 6f, 10f ), Rng.Float( 0.6f, 1f ) );
					}
				}
				break;
			case Act.Mirror:
				if ( (float)sinceCourtThrow < dt + 0.001f && a > 1f ) flare = MathF.Max( flare, 1.5f );
				break;
			case Act.Cage:
				if ( a < CageAt ) Inward( OrbAt, 2f, new Color( 0.85f, 0.45f, 0.9f, 0.85f ), 0.7f );
				if ( Crossed( CageAt ) ) { Burst( OrbAt, new Color( 0.85f, 0.45f, 0.9f, 0.85f ), 14, 6f ); flare = MathF.Max( flare, 3f ); }
				break;
			case Act.Stunned:
			case Act.Choke:
			{
				// Dizzy sparks circling her head.
				var t = (float)Clock.Now * 4f;
				for ( var i = 0; i < 3; i++ )
				{
					var ang = t + i * MathF.Tau / 3f;
					if ( Rng.Float() < 0.5f ) GpuFx.SandPuff( HeadAt + Vector3.Up * 0.9f + new Vector3( MathF.Cos( ang ), 0f, MathF.Sin( ang ) ) * 1.1f, Vector3.Zero, act == Act.Stunned ? SongPink : CrystalLight, 4f, 0.3f );
				}
				break;
			}
		}
		// The Empress: green sparks rising off her crown.
		if ( Empress && crown is not null && IsInstanceValid( crown ) && Rng.Float() < 0.35f )
			GpuFx.SandPuff( crown.GlobalPosition + Rng.InSphere( 0.8f ) + Vector3.Up * 0.6f, Vector3.Up * Rng.Float( 1f, 2.5f ) + Rng.InSphere( 0.4f ), SparkGreen, Rng.Float( 3f, 6f ), Rng.Float( 0.6f, 1.1f ) );
		flairA = a;
		// A flash of light on the big beats, dying away.
		if ( flare > 0f )
		{
			glowLight.LightEnergy += flare;
			flare = MathF.Max( 0f, flare - dt * 12f );
		}
		if ( act == Act.Guard || act == Act.Pearls || act == Act.Cage ) orbLight.LightEnergy += 1.5f + MathF.Sin( (float)Clock.Now * 12f ) * 0.5f;
	}

	/// <summary> Light drawn in toward a point from round it. </summary>
	static void Inward( Vector3 at, float radius, Color colour, float rate )
	{
		if ( Rng.Float() > rate ) return;
		var from = at + Rng.OnSphere() * radius;
		GpuFx.SandPuff( from, (at - from) * 1.6f, colour, Rng.Float( 3f, 6f ), 0.6f );
	}

	/// <summary> Bubbles and light pouring out of her mouth along where she looks. </summary>
	void Pour( Vector3 at, Color colour, float rate )
	{
		if ( Rng.Float() > rate ) return;
		var look = (EyesAt - HeadAt).SafeNormal();
		var dir = (Forward * 0.8f + look * 0.2f + Rng.InSphere( 0.35f )).SafeNormal();
		GpuFx.SandPuff( at, dir * Rng.Float( 4f, 8f ), colour, Rng.Float( 5f, 10f ), Rng.Float( 0.6f, 1f ) );
	}

	static void Burst( Vector3 at, Color colour, int count, float speed )
	{
		for ( var i = 0; i < count; i++ ) GpuFx.SandPuff( at, Rng.OnSphere() * Rng.Float( speed * 0.5f, speed ), colour, Rng.Float( 4f, 8f ), Rng.Float( 0.4f, 0.8f ) );
	}

	/// <summary> Shards of violet crystal flying off her crown as it bursts out bigger. </summary>
	void CrownShards( int count )
	{
		if ( crown is null || !IsInstanceValid( crown ) ) return;
		var at = crown.GlobalPosition;
		for ( var i = 0; i < count; i++ )
		{
			var holder = new Node3D { Name = "Crown Shard" };
			GetTree().CurrentScene.AddChild( holder );
			holder.GlobalPosition = at + Rng.InSphere( 0.6f );
			holder.AddChild( new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3( 0.12f, Rng.Float( 0.3f, 0.6f ), 0.12f ) }, MaterialOverride = crystal } );
			var gib = Gib.Attach( holder, null, 0.12f / U.In, 20f, 0.2f, (Rng.OnSphere() + Vector3.Up * 0.8f).SafeNormal() * Rng.Float( 5f, 10f ), GooColor );
			gib.AngularVelocity = Rng.InSphere( 9f );
		}
		Sfx.Play( "glass_break", at, 1.4f, 1.2f );
	}
}
