using Godot;

/// <summary>
/// The Lantern Mother's effects for every move in every phase (user's ask 12/8: all her moves go hard), on every copy of the
/// game: light streaming into her lure as she drinks the lamps and a ring of black as they die; rings of green rolling off
/// the lure while it hypnotises; silt kicked up under her and bubbles off her as she lunges; the water drawn into her mouth
/// before the breath and the gulp; her belly bursting with bubbles at the brood call; a flash at each hook volley; veil
/// shreds and sparks as she unveils; the sunrise; sparks drawn into the Last Light and dizzy sparks when it breaks; motes
/// rising off the Drowned Sun.
/// </summary>
public partial class LanternMother
{
	Act flairAct = Act.Arrive;
	float flairA, flash;

	static readonly Color Ink = new( 0.03f, 0.02f, 0.06f, 0.9f );
	static readonly Color Spark = new( 0.78f, 1f, 0.5f, 0.85f );
	static readonly Color Silt = new( 0.35f, 0.3f, 0.4f, 0.7f );

	void Flair( float dt )
	{
		if ( IsDead || body is null ) return;
		var a = (float)sinceAct;
		if ( act != flairAct ) { flairAct = act; flairA = 0f; }
		bool Crossed( float at ) => flairA < at && a >= at;
		var lureAt = LureAt;
		switch ( act )
		{
			case Act.LightsOut:
				if ( a < 1.4f ) Inward( lureAt, 4f, Spark, 1f );
				if ( Crossed( 1.4f ) ) { Ring( lureAt, Ink, 36, 10f ); flash = 4f; }
				break;
			case Act.Lure:
				if ( a >= LureWindUp && ((int)(a * 2.5f) != (int)(flairA * 2.5f)) ) Ring( lureAt, Spark, 20, 5f );
				break;
			case Act.Lunge:
				if ( a < LungeWindUp )
				{
					if ( Rng.Float() < 0.5f ) GpuFx.SandPuff( GlobalPosition with { Y = Floor( GlobalPosition ) + 0.2f } + Rng.OnSphere().Flat() * 3f, Vector3.Up * Rng.Float( 0.5f, 1.5f ), Silt, Rng.Float( 6f, 10f ), 1f );
				}
				else
				{
					if ( Rng.Float() < 0.7f ) WaterBubble.Create( GlobalPosition + Rng.InSphere( 2.5f ), Rng.Float( 0.3f, 0.8f ), 0f, Rng.Float( 0.5f, 1f ) );
					if ( Crossed( LungeWindUp ) ) Ring( GlobalPosition, new Color( 0.8f, 0.95f, 1f, 0.7f ), 24, 7f );
				}
				break;
			case Act.Breath:
				if ( a < BreathWindUp ) Inward( MouthAt, 6f, new Color( 0.6f, 0.7f, 0.9f, 0.6f ), 1f );
				break;
			case Act.Gulp:
				if ( a >= GulpWindUp && a < GulpWindUp + GulpTime )
				{
					// The water rushing into her mouth: streaks and bubbles from out in front.
					var mouth = MouthAt;
					for ( var i = 0; i < 2; i++ )
					{
						var from = mouth + (Forward + Rng.InSphere( 0.8f )).Normalized() * Rng.Float( 6f, 16f );
						GpuFx.SandPuff( from, (mouth - from) * 1.4f, new Color( 0.75f, 0.85f, 1f, 0.6f ), Rng.Float( 3f, 6f ), 0.7f );
					}
					if ( Rng.Float() < 0.4f ) WaterBubble.Create( mouth + Forward * Rng.Float( 3f, 8f ) + Rng.InSphere( 2f ), Rng.Float( 0.2f, 0.5f ), 0f, 0.6f );
				}
				break;
			case Act.Brood:
				if ( Crossed( 1f ) )
				{
					var under = GlobalPosition + Vector3.Down * belly * 0.6f;
					for ( var i = 0; i < 30; i++ ) WaterBubble.Create( under + Rng.InSphere( 2f ), Rng.Float( 0.3f, 0.9f ), Rng.Float( 0f, 0.3f ), Rng.Float( 0.6f, 1.2f ) );
					Ring( under, Spark, 18, 5f );
				}
				break;
			case Act.Hooks:
				if ( a < 0.9f ) Inward( MouthAt, 3f, Spark, 0.6f );
				if ( Crossed( 0.9f ) ) { Burst( MouthAt, new Color( 0.95f, 0.92f, 0.8f, 0.9f ), 14, 7f ); flash = 3f; }
				break;
			case Act.Unveil:
				if ( a < 1.2f ) Inward( body.GlobalPosition, 6f, Spark, 1f );
				if ( Crossed( 1.2f ) ) { Burst( body.GlobalPosition, Spark, 30, 10f ); flash = 8f; }
				break;
			case Act.Snap:
				if ( Crossed( SnapWindUp ) ) for ( var i = 0; i < 10; i++ ) WaterBubble.Create( MouthAt + Rng.InSphere( 1f ), Rng.Float( 0.2f, 0.5f ), 0f, 0.6f );
				break;
			case Act.Sunrise:
				if ( a < RiseAt )
				{
					Inward( lureAt, 7f, Spark, 1.4f );
					if ( Rng.Float() < 0.6f ) WaterBubble.Create( GlobalPosition + Rng.OnSphere().Flat() * Rng.Float( 3f, 6f ) + Vector3.Down * Rng.Float( 0f, 4f ), Rng.Float( 0.3f, 0.8f ), 0f, Rng.Float( 0.6f, 1.2f ) );
				}
				if ( Crossed( RiseAt ) ) { Ring( lureAt, Spark, 48, 14f ); Ring( lureAt, Ink, 30, 9f ); flash = 14f; }
				break;
			case Act.Wisps:
				if ( a < 0.9f ) Inward( lureAt, 3f, Spark, 1f );
				if ( Crossed( 0.9f ) ) flash = 5f;
				break;
			case Act.Spores:
				if ( a < SporeCast ) Inward( lureAt, 3f, Spark, 0.8f );
				if ( Crossed( SporeCast ) ) flash = 4f;
				break;
			case Act.Hunt:
				if ( Crossed( 0.5f ) ) Ring( lureAt, Ink, 30, 8f );
				if ( HuntTell && Rng.Float() < 0.5f ) Burst( lureAt, Spark, 2, 3f );
				break;
			case Act.LastLight:
			{
				var k = LastLightCharge;
				Inward( lureAt, 5f + 6f * k, Spark, 0.8f + 2f * k );
				if ( Rng.Float() < 0.3f + k ) WaterBubble.Create( lureAt + Rng.InSphere( 3f ), Rng.Float( 0.2f, 0.6f ), 0f, 0.5f );
				break;
			}
			case Act.Stunned:
			{
				var t = (float)Clock.Now * 4f;
				for ( var i = 0; i < 3; i++ )
				{
					var ang = t + i * MathF.Tau / 3f;
					if ( Rng.Float() < 0.5f ) GpuFx.SandPuff( body.GlobalPosition + Vector3.Up * 3.5f + new Vector3( MathF.Cos( ang ), 0f, MathF.Sin( ang ) ) * 2f, Vector3.Zero, Spark, 4f, 0.3f );
				}
				break;
			}
		}
		// The Drowned Sun: motes rising off her lure.
		if ( Sun && act != Act.Hunt && Rng.Float() < 0.4f )
			GpuFx.SandPuff( lureAt + Rng.InSphere( 0.8f ), Vector3.Up * Rng.Float( 0.8f, 2f ) + Rng.InSphere( 0.4f ), Spark, Rng.Float( 3f, 6f ), Rng.Float( 0.6f, 1.1f ) );
		flairA = a;
		if ( flash > 0f )
		{
			lureLight.LightEnergy += flash;
			flash = MathF.Max( 0f, flash - dt * 12f );
		}
	}

	/// <summary> Light drawn in toward a point from round it. </summary>
	static void Inward( Vector3 at, float radius, Color colour, float rate )
	{
		while ( rate > 0f )
		{
			if ( Rng.Float() < rate )
			{
				var from = at + Rng.OnSphere() * radius;
				GpuFx.SandPuff( from, (at - from) * 1.6f, colour, Rng.Float( 3f, 6f ), 0.6f );
			}
			rate -= 1f;
		}
	}

	/// <summary> A flat ring of puffs spreading out from a point. </summary>
	static void Ring( Vector3 at, Color colour, int count, float speed )
	{
		for ( var i = 0; i < count; i++ )
		{
			var ang = i * MathF.Tau / count;
			GpuFx.SandPuff( at, new Vector3( MathF.Cos( ang ), Rng.Float( -0.1f, 0.15f ), MathF.Sin( ang ) ) * speed * Rng.Float( 0.8f, 1.1f ), colour, Rng.Float( 5f, 9f ), Rng.Float( 0.6f, 1f ) );
		}
	}

	static void Burst( Vector3 at, Color colour, int count, float speed )
	{
		for ( var i = 0; i < count; i++ ) GpuFx.SandPuff( at, Rng.OnSphere() * Rng.Float( speed * 0.5f, speed ), colour, Rng.Float( 4f, 8f ), Rng.Float( 0.4f, 0.8f ) );
	}
}
