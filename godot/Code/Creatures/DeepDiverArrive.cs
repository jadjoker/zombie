using Godot;

/// <summary>
/// The Deep Diver's arrival (user's ask): unseen high above while a glowing ring and a growing shadow mark where it will land
/// (<see cref="DropWarn"/>), then it drops out of the sky fast, arms up, trailing bubbles (<see cref="DropFall"/>), and slams
/// into the sand in a deep crouch, one hand down: a blast of sand and goo, a shock ring, a hard shake for everyone and a hit
/// for anyone under it (<see cref="LandDamage"/> within <see cref="LandReach"/>). It rises, roars and wades in.
/// </summary>
public partial class DeepDiver
{
	Node3D dropMark;
	MeshInstance3D dropShadow, dropRing;
	bool roared;
	public static int LandHits;

	/// <summary> The drop, by the time into Arrive (host and joiners alike). </summary>
	void Drop( float a )
	{
		if ( a < LandAt )
		{
			var u = Seg( a, DropWarn, LandAt );
			GlobalPosition = GlobalPosition with { Y = ground + DropHeight * (1f - u * u) };
			MarkLanding( a, u, GlobalPosition with { Y = ground }, LandReach );
			if ( u > 0f ) for ( var i = 0; i < 3; i++ ) GpuFx.Bubble( ChestAt + Rng.InSphere( 3f ) + Vector3.Up * Rng.Float( 0f, 8f ), Rng.Float( 0.15f, 0.4f ), 0f, Rng.Float( 0.6f, 1.4f ) );
			return;
		}
		if ( !struck ) { struck = true; Landings++; PhaseAt = Clock.Now; Land( LandDamage, LandReach, 45f ); }
		if ( !roared && a >= LandAt + 1.2f )
		{
			roared = true;
			Sfx.Play( "hull_groan", PortholeAt, 2f, 0.5f );
			Sfx.Play( "queen_scream", PortholeAt, 1.2f, 0.45f );
			ShakeNear( ChestAt, 0.35f, 60f );
			for ( var i = 0; i < 20; i++ ) GpuFx.Bubble( PortholeAt + Rng.InSphere( 1.5f ), Rng.Float( 0.15f, 0.35f ), 0f, Rng.Float( 1.2f, 2.2f ) );
		}
	}

	/// <summary> Where it will land: a pulsing ring on the sand and a shadow that grows as it comes down. </summary>
	void MarkLanding( float a, float u, Vector3 spot, float reach )
	{
		var at = spot + Vector3.Up * 0.15f;
		if ( dropMark is null )
		{
			dropMark = new Node3D { Name = "Diver Drop Mark" };
			GetTree().CurrentScene.AddChild( dropMark );
			var shadowMat = new StandardMaterial3D { AlbedoColor = new Color( 0f, 0f, 0f, 0.55f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
			dropShadow = new MeshInstance3D { Name = "Shadow", Mesh = new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 0.05f, RadialSegments = 32 }, MaterialOverride = shadowMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			dropMark.AddChild( dropShadow );
			var ringMat = Sculpt.Glow( Goo, 2.2f );
			dropRing = new MeshInstance3D { Name = "Ring", Mesh = new TorusMesh { InnerRadius = LandReach - 0.35f, OuterRadius = LandReach, Rings = 48, RingSegments = 6 }, MaterialOverride = ringMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			dropMark.AddChild( dropRing );
			Sfx.Play( "queen_charge", at, 1f, 0.5f );
		}
		dropMark.GlobalPosition = at;
		var r = MathX.Lerp( 1.5f, 6.5f, u * u );
		dropShadow.Scale = new Vector3( r, 1f, r );
		var pulse = (1f + 0.06f * MathF.Sin( a * 18f )) * reach / LandReach;
		dropRing.Scale = new Vector3( pulse, 0.3f, pulse );
	}

	/// <summary> The slam into the sand: a hit within reach, a ring out to ring. </summary>
	void Land( float damage, float reach, float ring )
	{
		if ( dropMark is not null && IsInstanceValid( dropMark ) ) dropMark.QueueFree();
		dropMark = null;
		GlobalPosition = GlobalPosition with { Y = ground };
		feetSet = false;
		crouchV += 16f; leanV += 3f; headPitchV += 6f;
		var scene = GetTree().CurrentScene;
		var at = GlobalPosition;
		SeaStir.Blast( at, 3f );
		SeaStir.SiltRing( at, 5f );
		AlienBlast.Spawn( scene, at + Vector3.Up, 1.8f );
		for ( var i = 0; i < 36; i++ )
		{
			var ang = i / 36f * MathF.Tau;
			var o = new Vector3( MathF.Cos( ang ), 0f, MathF.Sin( ang ) );
			GpuFx.SandPuff( at + o * Rng.Float( 2f, 5f ) + Vector3.Up * 0.5f, o * Rng.Float( 10f, 20f ) + Vector3.Up * Rng.Float( 2f, 6f ), new Color( 0.55f, 0.52f, 0.42f ), Rng.Float( 60f, 100f ), Rng.Float( 2f, 3.5f ) );
		}
		for ( var i = 0; i < 30; i++ ) GpuFx.Bubble( at + Rng.InSphere( 5f ).Flat() + Vector3.Up, Rng.Float( 0.2f, 0.5f ), 0f, Rng.Float( 1.2f, 2.5f ) );
		ShockRing.Send( scene, at, 24f, ring, Puppet ? 0f : RingDamage, 0f, this, sand: true );
		Sfx.Play( "kraken_slam", at, 2.2f, 0.45f );
		Sfx.Play( "missile_boom", at, 1.8f, 0.5f );
		Sfx.Play( "hermit_slam", at, 1.6f, 0.6f );
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			var d = p.RealPosition.DistanceTo( at );
			p.Juice?.Shake( 1.8f * MathX.Clamp( 1f - d / 160f, 0.3f, 1f ) );
			if ( Puppet || d > reach || p.Controller is not { } c || c.Scripted ) continue;
			LandHits++;
			p.Health?.OnDamage( new DamageInfo { Damage = damage, Attacker = this, Position = p.RealPosition + Vector3.Up, Origin = at } );
			NetPlayer.Push( c, (p.RealPosition - at).Flat().SafeNormal() * 14f + Vector3.Up * 6f );
		}
	}
}
