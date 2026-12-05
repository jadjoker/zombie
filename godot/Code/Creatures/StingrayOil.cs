using Godot;

/// <summary>
/// The oil (issue #64), every frame on every copy (host and joiners alike, from the act and where it is, so a joiner's
/// slicks fall where the host's do): the thin trail it leaves gliding, the puddle a dive splashes where it pulls out (the
/// king's throws a ring of them), the slick it lies in while watched, the sparks off the flint as it scrapes it before a
/// Flint Flick (sparks landing on a slick light it) and fuel dripping off it.
/// </summary>
public partial class Stingray
{
	Vector3 lastDrop;
	bool dropStarted;
	Act oilSeen = Act.Prowl;
	OilSlick hideSlick;
	TimeSince sinceSpark = 99f, sinceDrip;

	void OilFrame( float dt )
	{
		if ( IsDead || body is null ) return;
		var pos = GlobalPosition;
		var a = (float)sinceAct;
		if ( oilSeen != act )
		{
			if ( oilSeen == Act.Dive && act == Act.Recover ) Splash();
			oilSeen = act;
		}
		// The trail: a small slick every few metres while it glides low.
		if ( !dropStarted ) { lastDrop = pos; dropStarted = true; }
		var low = pos.Y - groundMax < CruiseHeight + 0.4f * Size;
		if ( act == Act.Prowl && !watched && !Underground && low && (pos - lastDrop).Flat().Length() > TrailSpacing * (King ? 1.8f : 1f) )
		{
			lastDrop = pos;
			OilSlick.Spill( this, pos, TrailRadius * (King ? 2f : 1f), TrailLife, 0.3f );
		}
		// Watched: it lies in a slick of its own.
		if ( act == Act.Prowl && watched && (hideSlick is null || !IsInstanceValid( hideSlick ) || (hideSlick.GlobalPosition - pos).Flat().Length() > HideRadius * Size) )
		{
			hideSlick = OilSlick.Spill( this, pos, HideRadius * Size, 10f, 0.4f );
			Hides++;
		}
		// Scraping the flint: sparks off the tail; late in the scrape they land on the floor under it.
		if ( act == Act.Flick && a < FlickWindup && sinceSpark > 0.07f && GetTree()?.CurrentScene is Node3D scene )
		{
			sinceSpark = 0f;
			var flint = FlintAt;
			FlintSparks.Burst( scene, flint, Vector3.Up, 5, Size );
			if ( a > FlickWindup * 0.6f ) OilSlick.IgniteNear( flint with { Y = groundMax }, 0.4f * Size );
		}
		// Fuel dripping off it.
		if ( sinceDrip > (King ? 0.15f : 0.4f) && !Underground )
		{
			sinceDrip = 0f;
			var at = Rng.Float() < 0.5f ? FlintAt : body.GlobalTransform * new Vector3( Rng.Float( -HalfSpan, HalfSpan ) * 0.8f, -0.05f, Rng.Float( -0.2f, 0.4f ) );
			GpuFx.SandPuff( at, Vector3.Down * 0.6f, new Color( 0.02f, 0.02f, 0.03f, 0.85f ), 1.2f * Size, 0.9f );
		}
	}

	/// <summary> A dive pulled out: a puddle of oil where it skids (the king throws a ring of them with his shockwave). </summary>
	void Splash()
	{
		Splashes++;
		var at = GlobalPosition with { Y = groundMax };
		if ( !King ) { OilSlick.Spill( this, at, SplashRadius, SplashLife, 0.35f ); return; }
		OilSlick.Spill( this, at, SplashRadius * 1.4f, SplashLife, 0.5f );
		for ( var i = 0; i < 6; i++ )
		{
			var angle = i * MathF.Tau / 6f + 0.3f;
			OilSlick.Spill( this, at + new Vector3( MathF.Cos( angle ), 0f, MathF.Sin( angle ) ) * DiveShockRadius * 0.85f, 1.4f, SplashLife, 0.6f );
		}
	}
}
