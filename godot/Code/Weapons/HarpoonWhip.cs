using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Whiplash, the 4 Barrel Harpoon's capstone (issue #51, user's design; it replaced Depth Charge). With all four barrels
/// loaded, right click fires every harpoon at once: they seek up to four enemies in a cone in front (`HookFx.WhipCone`,
/// out to the harpoon's range). Two or more hooked: the lines whip them into each other (the meeting point is a heavy
/// one or a boss if any is hooked, which stays put), they slam together in a blue shockwave (`BlueBlast`) and ricochet
/// back out, flung away from the hit. One hooked: it is lifted and slammed into the floor. None: the four fan out and
/// come back. It spends the whole load. The slam is a big gory blast (`Explode`, user's ask).
/// </summary>
public partial class HarpoonWhip : Node3D
{
	enum Phase { Fly, Taut, Swing, Whip, Back }
	Phase phase;
	float clock;
	PlayerWeapon weapon;
	PlayerController owner;
	Vector3 meet;
	bool slammed;
	readonly List<Hook> hooks = new();
	readonly List<Creature> targets = new();
	readonly List<GrabbedBody> pulled = new();
	// The swing out: each pulled one's enemy to swat (or none) and where it swings to.
	readonly Dictionary<GrabbedBody, Creature> swatAt = new();
	readonly Dictionary<GrabbedBody, Vector3> swingTo = new();
	readonly HashSet<Creature> swatted = new();

	class Hook
	{
		public Node3D Head;
		public MeshInstance3D Line;
		public Creature Target;
		public Vector3 Offset, Point, From;
	}

	public static HarpoonWhip Fire( PlayerWeapon weapon, PlayerController owner, Vector3 eye, Vector3 forward )
	{
		var w = new HarpoonWhip { Name = "Harpoon Whip", weapon = weapon, owner = owner };
		owner.GetTree().CurrentScene.AddChild( w );
		w.GlobalPosition = weapon.LinePoint();
		HookFx.Whips++;
		w.Seek( eye, forward );
		return w;
	}

	int Rank => Skills.Rank( owner, SkillId.Whiplash );
	// The rest of Catch of the Day feeds the whip (user's ask): Strong Arm whips faster, Barbed Hooks dig in (tender and
	// bleeding on the line, a heavy anchor too), Bowling flings them further back out to bowl more over.
	float Quick => 1f + HookFx.StrongArmPer * Skills.Rank( owner, SkillId.StrongArm );
	float Fling => HookFx.WhipFling * (1f + HookFx.WhipBowlPer * Skills.Rank( owner, SkillId.Bowling ));
	float crushTick;

	/// <summary> The enemies in the cone with a clear line to them, nearest the crosshair first, at most one a hook. </summary>
	void Seek( Vector3 eye, Vector3 forward )
	{
		var reach = weapon.HarpoonReach;
		var cos = MathF.Cos( MathX.Rad( HookFx.WhipCone ) );
		var found = new List<(Creature c, float score)>();
		var exclude = new Godot.Collections.Array<Rid> { owner.GetRid() };
		HookFx.WhipSkipped = "";
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || c.Grabbed ) continue;
			var at = SkillFx.NearestPart( c, eye );
			var to = at - eye;
			var d = to.Length();
			if ( d > reach || d < 0.3f ) { HookFx.WhipSkipped += $" {c.Name}: {d:0.0} m;"; continue; }
			var along = to.Dot( forward ) / d;
			if ( along < cos ) { HookFx.WhipSkipped += $" {c.Name}: off the cone;"; continue; }
			// A leg on the sand traces into the ground: clear if the ray reaches near the part, or the body's middle is in sight.
			var tr = Trace.Ray( owner, eye, at, Layers.World, exclude );
			if ( tr.Hit && tr.HitPosition.DistanceTo( at ) > 0.6f && Trace.Ray( owner, eye, c.GlobalPosition + Vector3.Up * 0.5f, Layers.World, exclude ).Hit ) { HookFx.WhipSkipped += $" {c.Name}: blocked by {tr.Node?.Name};"; continue; }
			found.Add( (c, (1f - along) * 40f + d * 0.05f) );
		}
		found.Sort( ( a, b ) => a.score.CompareTo( b.score ) );
		for ( var i = 0; i < found.Count && i < HarpoonModel.Barrels; i++ ) targets.Add( found[i].c );

		var side = forward.Cross( Vector3.Up ).SafeNormal();
		if ( side == Vector3.Zero ) side = Vector3.Right;
		for ( var i = 0; i < HarpoonModel.Barrels; i++ )
		{
			var h = new Hook { From = GlobalPosition };
			h.Head = new Node3D { Name = $"Whip Hook {i}" };
			AddChild( h.Head );
			h.Head.GlobalPosition = GlobalPosition;
			HarpoonModel.BuildHead( h.Head, 1f, true );
			h.Line = GunKit.Line( this, Rope, 0.008f );
			if ( targets.Count > 0 )
			{
				h.Target = targets[i % targets.Count];
				h.Offset = Rng.OnSphere() * 0.2f;
			}
			else
			{
				// Nothing to seek: the four fan out across the cone and come back.
				var spread = (i - 1.5f) / 1.5f;
				var dir = (forward + side * spread * 0.45f + Vector3.Up * ((i % 2) - 0.5f) * 0.15f).Normalized();
				var tr = Trace.Ray( owner, eye, eye + dir * reach, Layers.World, exclude );
				h.Point = tr.Hit ? tr.HitPosition : eye + dir * reach;
			}
			hooks.Add( h );
		}
		HookFx.WhipTargets = targets.Count;
	}

	static StandardMaterial3D ropeMaterial;
	static StandardMaterial3D Rope => ropeMaterial ??= new StandardMaterial3D { AlbedoColor = new Color( 0.86f, 0.74f, 0.5f ), Roughness = 0.9f };

	public override void _Process( double delta )
	{
		if ( !IsInstanceValid( owner ) || !IsInstanceValid( weapon ) ) { Finish(); return; }
		using var remoteSounds = Sfx.Remote( owner );
		using var counts = NetCreatures.OwnerRuns( owner );
		var dt = (float)delta;
		clock += dt;
		targets.RemoveAll( c => !IsInstanceValid( c ) || c.IsDead );
		switch ( phase )
		{
			case Phase.Fly:
				// The hooks shoot out and seek their enemies.
				var t = MathX.Clamp( clock * Quick / HookFx.WhipFlyTime, 0f, 1f );
				foreach ( var h in hooks )
				{
					var end = Aim( h );
					var from = weapon.LinePoint();
					var at = from.Lerp( end, t * t * (3f - 2f * t) );
					PlaceHead( h, at, (end - from).SafeNormal() );
				}
				if ( t >= 1f ) Strike();
				break;
			case Phase.Taut:
				// The lines snap taut and quiver.
				foreach ( var h in hooks ) PlaceHead( h, Aim( h ) + Rng.OnSphere() * 0.04f, (Aim( h ) - weapon.LinePoint()).SafeNormal() );
				if ( clock * Quick >= HookFx.WhipTautTime ) BeginSwing();
				break;
			case Phase.Swing:
				Swing( dt );
				break;
			case Phase.Whip:
				Whip( dt );
				break;
			case Phase.Back:
			{
				var home = weapon.LinePoint();
				var done = true;
				foreach ( var h in hooks )
				{
					var to = home - h.Head.GlobalPosition;
					var step = HookFx.ReturnSpeed * 1.2f * dt;
					if ( to.Length() > step + 0.05f && to.Length() < HookFx.HarpoonRange * 2f ) { done = false; PlaceHead( h, h.Head.GlobalPosition + to.Normalized() * step, -to.Normalized() ); }
					else { h.Head.Visible = false; h.Line.Visible = false; }
				}
				if ( done || clock > 2f ) { Finish(); return; }
				break;
			}
		}
		foreach ( var h in hooks ) if ( h.Head.Visible ) GunKit.Lay( h.Line, weapon.LinePoint(), h.Head.GlobalPosition - h.Head.GlobalBasis.Y * 0.32f );
	}

	Vector3 Aim( Hook h )
	{
		if ( h.Target is not null && IsInstanceValid( h.Target ) && !h.Target.IsDead ) h.Point = SkillFx.NearestPart( h.Target, weapon.LinePoint() ) + h.Offset;
		return h.Point;
	}

	static void PlaceHead( Hook h, Vector3 at, Vector3 dir )
	{
		h.Head.GlobalPosition = at;
		if ( dir != Vector3.Zero ) h.Head.GlobalBasis = GunKit.Along( dir );
	}

	/// <summary> The hooks bite: each does a harpoon's damage. </summary>
	void Strike()
	{
		phase = Phase.Taut;
		clock = 0f;
		if ( targets.Count == 0 ) { Sfx.Play2D( "harpoon_unhook", 0.6f ); Back(); return; }
		foreach ( var h in hooks )
		{
			if ( h.Target is null || !IsInstanceValid( h.Target ) || h.Target.IsDead ) continue;
			var wasAlive = !h.Target.IsDead;
			SkillFx.HitPart( h.Target, weapon.HarpoonDamage, weapon.LinePoint(), owner );
			HookFx.WhipHooks++;
			if ( wasAlive ) { weapon.MarkHit(); if ( h.Target.IsDead ) weapon.MarkKill(); }
			Sfx.Play( "trident_pierce", h.Point, 0.9f, Rng.Float( 0.95f, 1.1f ) );
			HookFx.Tenderise( h.Target, HookFx.TenderTime + HookFx.WhipTime );
		}
		Sfx.Play2D( "harpoon_reel", 0.9f, 1.15f );
		Controls.Rumble( 0.35f );
		targets.RemoveAll( c => !IsInstanceValid( c ) || c.IsDead );
		if ( targets.Count == 0 ) Back();
	}

	static bool CanMove( Creature c ) => c.Pullable && !c.Puppet && !c.Grabbed && !HookFx.IsBoss( c );

	/// <summary>
	/// The lines catch and swing out (user's ask): each light one is swung at another enemy within `WhipSwingReach` of it
	/// and swats it for a little, or a little out from the middle if none is near. Then the whip.
	/// </summary>
	void BeginSwing()
	{
		phase = Phase.Swing;
		clock = 0f;
		// Where they meet: a heavy one stays put and the rest are slammed into it; else the middle of them.
		var anchor = targets.Find( c => !CanMove( c ) );
		if ( anchor is not null ) meet = SkillFx.NearestPart( anchor, weapon.LinePoint() );
		else
		{
			var sum = Vector3.Zero;
			foreach ( var c in targets ) sum += SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up );
			meet = sum / targets.Count;
		}
		foreach ( var c in targets )
		{
			if ( !CanMove( c ) ) continue;
			var g = GrabbedBody.Grab( weapon, owner, c, 0f );
			g.StunOnLand = HookFx.ReelStun;
			pulled.Add( g );
		}
		foreach ( var g in pulled )
		{
			Creature best = null;
			var bestD = HookFx.WhipSwingReach;
			foreach ( var c in Creature.Everyone )
			{
				if ( !IsInstanceValid( c ) || !c.IsEnemy || c.IsDead || targets.Contains( c ) ) continue;
				var d = SkillFx.NearestPart( c, g.Centre ).DistanceTo( g.Centre );
				if ( d < bestD ) { bestD = d; best = c; }
			}
			swatAt[g] = best;
			var away = (g.Centre - meet).Flat().SafeNormal();
			if ( away == Vector3.Zero ) away = (g.Centre - owner.GlobalPosition).Flat().SafeNormal();
			swingTo[g] = best is not null ? SkillFx.NearestPart( best, g.Centre ) : g.Centre + away * HookFx.WhipSwingOut + Vector3.Up * 0.6f;
		}
		Sfx.Play2D( "whip_swing", 0.8f, Rng.Float( 0.95f, 1.08f ) );
	}

	void Swing( float dt )
	{
		pulled.RemoveAll( g => !IsInstanceValid( g ) || !g.IsHeld );
		var over = clock * Quick >= HookFx.WhipSwingTime;
		foreach ( var g in pulled )
		{
			if ( !swingTo.TryGetValue( g, out var goal ) ) continue;
			var victim = swatAt.GetValueOrDefault( g );
			if ( victim is not null && IsInstanceValid( victim ) && !victim.IsDead ) goal = SkillFx.NearestPart( victim, g.Centre );
			g.HoldAt( goal, dt * Quick * 1.6f );
			if ( !IsInstanceValid( g ) || !g.IsHeld ) continue;
			// It lands on the swing's enemy when they touch (or as the swing ends).
			if ( victim is not null && IsInstanceValid( victim ) && !victim.IsDead && !swatted.Contains( victim )
				&& (over || g.Centre.DistanceTo( goal ) < 1.3f) )
				Swat( g, victim );
		}
		foreach ( var h in hooks ) PlaceHead( h, Aim( h ), (Aim( h ) - weapon.LinePoint()).SafeNormal() );
		if ( over || pulled.Count == 0 ) BeginWhip();
	}

	void Swat( GrabbedBody g, Creature victim )
	{
		swatted.Add( victim );
		HookFx.WhipSwats++;
		var at = SkillFx.NearestPart( victim, g.Centre );
		PlayerPerks.Hurt( victim, HookFx.WhipSwatDamage * weapon.UpgradeScale, at, g.Centre, owner );
		if ( victim.Gibs is { } recipe ) GibKit.Chips( recipe, at, (at - g.Centre).SafeNormal(), (g.Centre - at).SafeNormal(), 0.15f, 2, 1.2f );
		Sfx.Play( "dive_impact", at, 0.6f, Rng.Float( 1.1f, 1.3f ) );
		owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.15f );
	}

	/// <summary> The lines whip: the light enemies are dragged together (or one up and over into the floor). </summary>
	void BeginWhip()
	{
		phase = Phase.Whip;
		clock = 0f;
		Sfx.Play2D( "whip_crack", 1f, Rng.Float( 0.96f, 1.05f ) );
		owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.25f );
		if ( targets.Count == 1 )
		{
			// Alone: lifted up, then over into the floor.
			var floor = Trace.Ray( owner, meet, meet + Vector3.Down * 20f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
			meet = floor.Hit ? floor.HitPosition : meet with { Y = SeaTerrain.HeightAt( meet.X, meet.Z ) };
		}
	}

	void Whip( float dt )
	{
		pulled.RemoveAll( g => !IsInstanceValid( g ) || !g.IsHeld );
		var single = targets.Count == 1;
		var lift = single && clock * Quick < HookFx.WhipLiftTime;
		var arrived = true;
		for ( var i = 0; i < pulled.Count; i++ )
		{
			var g = pulled[i];
			// Each comes in a little off the middle, so they meet body to body.
			var away = (g.Centre - meet).SafeNormal();
			var goal = single ? meet + Vector3.Up * 0.5f : meet + away * 0.6f;
			if ( lift ) goal = g.Centre + Vector3.Up * 6f;
			g.HoldAt( goal, dt * Quick );
			if ( IsInstanceValid( g ) && g.IsHeld && g.Centre.DistanceTo( goal ) > (single ? 1.2f : 0.6f) ) arrived = false;
		}
		foreach ( var h in hooks ) PlaceHead( h, Aim( h ), (Aim( h ) - weapon.LinePoint()).SafeNormal() );
		Barbs( dt );
		if ( (!lift && arrived) || clock * Quick >= HookFx.WhipTime ) Slam();
	}

	/// <summary> Barbed Hooks on the ones the lines don't move (a heavy anchor, a boss): grabbed ones get it from `GrabbedBody`. </summary>
	void Barbs( float dt )
	{
		var crush = Skills.Rank( owner, SkillId.Crusher );
		if ( crush <= 0 || (crushTick -= dt) > 0f ) return;
		crushTick = 0.25f;
		foreach ( var c in targets )
		{
			if ( !IsInstanceValid( c ) || c.IsDead || c.Grabbed ) continue;
			var at = SkillFx.NearestPart( c, weapon.LinePoint() );
			PlayerPerks.Hurt( c, HookFx.CrusherPer * crush * 0.25f * weapon.UpgradeScale, at, at, owner );
			HookFx.WhipBarbs++;
		}
	}

	/// <summary> They meet: a blue shockwave, a blow to each, then they ricochet back out. </summary>
	void Slam()
	{
		if ( slammed ) return;
		slammed = true;
		HookFx.WhipSlams++;
		var damage = HookFx.WhipDamage( Rank ) * weapon.UpgradeScale;
		Explode();
		PlayerPerks.HurtCreatures( meet, HookFx.WhipRadius, damage, owner );
		foreach ( var g in pulled )
		{
			if ( !IsInstanceValid( g ) || !g.IsHeld ) continue;
			var away = (g.Centre - meet).Flat().SafeNormal();
			if ( away == Vector3.Zero ) away = (g.Centre - owner.GlobalPosition).Flat().SafeNormal();
			// The ricochet: flung back out from the hit (one slammed into the floor just bounces and drops).
			g.Release( targets.Count == 1 ? Vector3.Up * 3f : away * Fling + Vector3.Up * 4f );
		}
		pulled.Clear();
		foreach ( var c in targets ) if ( IsInstanceValid( c ) && !c.IsDead && !c.Grabbed ) c.Stun( HookFx.ReelStun );
		Back();
	}

	/// <summary>
	/// The slam's explosion (user's ask: graphic and explosive): the blue shockwave ring, a fireball, gore bursting off
	/// every hooked enemy (its own gibs and blood thrown out from the hit, splats on the floor), a boom and a hard shake.
	/// </summary>
	void Explode()
	{
		var scene = GetTree().CurrentScene;
		BlueBlast.Spawn( scene, meet, HookFx.WhipRadius * 1.3f );
		BlueBlast.Spawn( scene, meet + Vector3.Up * 0.3f, HookFx.WhipRadius * 0.6f );
		AlienBlast.Spawn( scene, meet, HookFx.WhipBlastSize );
		var gore = GoreSystem.Get( this );
		var floor = Trace.Ray( owner, meet + Vector3.Up * 0.5f, meet + Vector3.Down * 6f, Layers.World, new Godot.Collections.Array<Rid> { owner.GetRid() } );
		foreach ( var c in targets )
		{
			if ( !IsInstanceValid( c ) ) continue;
			HookFx.WhipGore++;
			var at = SkillFx.NearestPart( c, meet );
			var away = (at - meet).SafeNormal();
			if ( away == Vector3.Zero ) away = Rng.OnSphere();
			if ( c.Gibs is { } recipe )
			{
				GibKit.Burst( recipe, at, away + Vector3.Up * 0.4f, 0.28f, HookFx.WhipGibs, 2.2f );
				GibKit.Chips( recipe, at, away, -away, 0.2f, 3, 1.6f );
			}
			if ( gore is null ) continue;
			gore.GooBurst( at, away + Vector3.Up * 0.5f, c.Blood, 18, 340f, 1.4f );
			gore.GooSpray( at, away, 24, c.Blood, 220f, 0.7f, 1.6f );
			gore.GooSpray( at, Vector3.Up + away * 0.3f, 12, c.Blood, 160f );
			if ( floor.Hit ) gore.GooSplat( floor.HitPosition + away * Rng.Float( 0.4f, 1.6f ), floor.Normal, Rng.Float( 1.4f, 2.2f ), c.Blood );
			gore.Squelch( at, 1f, Rng.Float( 0.8f, 1f ) );
		}
		Sfx.Play( "missile_boom", meet, 1f, 0.8f );
		Sfx.Play( "dive_impact", meet, 1f, 0.75f );
		Sfx.Play2D( "missile_boom", 0.35f, 0.7f );
		Jetpack.SlamBubbles( meet, Vector3.Up, 1f );
		SeaStir.Blast( meet, HookFx.WhipRadius * 2.5f );
		owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.Shake( 0.75f );
		owner.GetNodeOrNull<CameraJuice>( "CameraJuice" )?.KickFov( 4f );
		Controls.Rumble( 0.85f );
	}

	void Back()
	{
		phase = Phase.Back;
		clock = 0f;
	}

	void Finish()
	{
		foreach ( var g in pulled ) if ( IsInstanceValid( g ) && g.IsHeld ) g.Release( Vector3.Down );
		pulled.Clear();
		QueueFree();
	}

	public override void _ExitTree()
	{
		foreach ( var g in pulled ) if ( IsInstanceValid( g ) && g.IsHeld ) g.Release( Vector3.Down );
	}
}
