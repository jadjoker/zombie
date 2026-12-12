using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Teammate horseplay (friendslop patch, user's ask 12/11, issue #97): robots' tools shove, yank, fling, squash and zap
/// each other. Never damage, only movement and a laugh. The machine of the robot using the tool decides (it sees its own
/// shot hit the teammate's copy), then `Send` tells every machine (`Net.SendTeam`): each one plays the sound and the look
/// on that robot, and only the teammate's own machine moves it (each machine moves its own robot, so everyone then sees it
/// fly). The black hole (open on every machine) and surfing a surge (from where the copies are) are worked out on the
/// teammate's own machine instead. The Hook reels a teammate in (Whiplash throws them into the slam), Pinball's bumpers
/// pop them, the Kraken's tentacles launch them, the Vac's black hole sucks them in and spits them out, the Eel's arc
/// jumps to them, Rocket-Bot's blast throws them like a rocket jump, a Trident-Bot's surge carries one riding behind it,
/// Chef-Bot's mallet squashes them flat, and Captain-Bot's cannon fires one standing at its mouth (fastball special).
/// </summary>
public static class TeamPlay
{
	public enum Kind { Shove, Lob, Zap, Bump, Launch, Pancake, Fastball, Siphon, Refuel }
	public const float ZapStun = 0.5f, ZapCooldown = 2f, BumpRehit = 0.8f, PancakeTime = 1f, PancakeStun = 1f;
	public const float FastballSpeed = 22f, FastballUp = 4f, LoadReach = 2.2f;
	public const float SurfSpeed = 11f, SurfBehind = 3f, SurfSide = 1.6f;
	/// <summary> Kraken-Bot's siphon on a teammate (a troll, user's ask 12/11): it drains them for ammo, never below `SiphonFloor` of their health. </summary>
	public const float SiphonTime = 4f, SiphonDrain = 8f, SiphonFloor = 0.2f, HealthPerDart = 4f;
	/// <summary> Tests: what this machine's own robot got (or, for `Sent`, what this machine's tools sent). </summary>
	public static int Yanks, Throws, Bumps, Launches, Sucks, Spits, Zaps, Rockets, Surfs, Pancakes, Fastballs, Siphoned, Refuelled, Sent;
	/// <summary> Tests: health this machine's robot lost to a teammate's siphon. </summary>
	public static float SiphonedHealth;
	/// <summary> Tests: rigs squashed flat on this machine (any robot's). </summary>
	public static int Squashed;
	/// <summary> Tests (one machine): the player's own tools act on their own robot as if it were a teammate's. </summary>
	public static bool TestSelf;
	static readonly Dictionary<PlayerSurvivor, double> lastZap = new(), lastBump = new();

	/// <summary> This machine decides what `owner`'s tools do to teammates (it is `owner`'s own machine). </summary>
	public static bool Runs( PlayerController owner ) => owner is not null && GodotObject.IsInstanceValid( owner ) && !owner.IsRemote;

	/// <summary> A robot `owner`'s tools can throw about: a teammate's (up or downed, not carried, not dead). </summary>
	public static bool Mate( PlayerController owner, PlayerSurvivor s )
		=> s is not null && GodotObject.IsInstanceValid( s ) && s.Controller is not null && s.Health is not null && !s.Health.IsDead
			&& s.CarriedBy is null && (s.Controller != owner || TestSelf);

	/// <summary> The middle of a robot's body. </summary>
	public static Vector3 Body( PlayerSurvivor s ) => s.Controller.GlobalPosition + Vector3.Up * (s.Downed ? 0.3f : 0.9f);

	/// <summary> This machine's robot, if it is a teammate of `owner` (for what every machine works out itself). </summary>
	public static PlayerSurvivor Mine( PlayerController owner )
	{
		var me = PlayerSurvivor.Local;
		return me is not null && Mate( owner, me ) ? me : null;
	}

	public static PlayerSurvivor MineNear( PlayerController owner, Vector3 at, float reach )
		=> Mine( owner ) is { } me && Body( me ).DistanceTo( at ) < reach ? me : null;

	/// <summary> `owner`'s nearest teammate within `reach` of `at` (any machine's robot), or null. </summary>
	public static PlayerSurvivor Nearest( PlayerController owner, Vector3 at, float reach )
	{
		PlayerSurvivor best = null;
		var bestD = reach;
		foreach ( var s in PlayerSurvivor.All )
		{
			if ( !Mate( owner, s ) ) continue;
			var d = Body( s ).DistanceTo( at );
			if ( d < bestD ) { bestD = d; best = s; }
		}
		return best;
	}

	/// <summary> The robot a hit node belongs to (its body), or null. </summary>
	public static PlayerSurvivor Of( Node node )
	{
		for ( var n = node; n is not null; n = n.GetParent() )
			if ( n is PlayerController c )
			{
				foreach ( var s in PlayerSurvivor.All ) if ( s.Controller == c ) return s;
				return null;
			}
		return null;
	}

	/// <summary>
	/// `owner`'s machine: something happens to teammate `s`. Done here (the look and sound, and the move if it is this
	/// machine's robot) and on every other machine (`Net.SendTeam`), where its own machine moves it.
	/// </summary>
	public static void Send( PlayerSurvivor s, Kind kind, Vector3 a, Vector3 b = default, float f = 0f )
	{
		if ( s?.Controller is null ) return;
		Sent++;
		RunAwards.Mine.Pranks++;
		Do( s, kind, a, b, f );
		Net.Instance?.SendTeam( s.Controller.NetPeer, (int)kind, a, b, f );
	}

	/// <summary> Every machine: teammate `s` gets `kind`. Its own machine moves it; every machine shows it. </summary>
	public static void Do( PlayerSurvivor s, Kind kind, Vector3 a, Vector3 b, float f )
	{
		if ( s?.Controller is not { } c || !GodotObject.IsInstanceValid( c ) ) return;
		var mine = !c.IsRemote;
		var body = Body( s );
		switch ( kind )
		{
			case Kind.Shove:
				if ( mine ) s.Shoved( a );
				break;
			case Kind.Lob:
				// a: where it lands, f: seconds; b.X: 1 for a throw into a whip slam, else a yank.
				Sfx.Play( b.X > 0.5f ? "team_fling" : "team_yoink", body, 0.8f, Rng.Float( 0.95f, 1.08f ) );
				if ( mine ) { if ( b.X > 0.5f ) Throws++; else Yanks++; Lob( s, a, f ); }
				break;
			case Kind.Zap:
				Sfx.Play( "team_zap", body, 0.7f, Rng.Float( 0.92f, 1.08f ) );
				Sparks( body, EelFx.Arc );
				if ( mine )
				{
					Zaps++;
					c.StunLeft = MathF.Max( c.StunLeft, ZapStun );
					if ( !s.Downed ) s.Shoved( c.Velocity * 0.3f + (c.GlobalPosition - a).Flat().SafeNormal() * 2f + Vector3.Up * 2.5f );
					s.Juice?.Shake( 0.35f );
					Controls.Rumble( 0.35f );
				}
				break;
			case Kind.Bump:
			{
				Sfx.Play( "team_boing", body, 0.8f, Rng.Float( 0.9f, 1.12f ) );
				if ( !mine ) break;
				Bumps++;
				var away = (c.GlobalPosition - a).Flat().SafeNormal();
				if ( away == Vector3.Zero ) away = Rng.OnSphere().Flat().SafeNormal();
				s.Shoved( away * f + Vector3.Up * f * 0.55f );
				s.Juice?.Shake( 0.25f );
				break;
			}
			case Kind.Launch:
				// a: where it came from, b.X: up speed, b.Y: out speed; b.Z: 1 for a rocket blast.
				Sfx.Play( "team_fling", body, 0.6f, Rng.Float( 0.95f, 1.08f ) );
				if ( !mine ) break;
				if ( b.Z > 0.5f ) Rockets++; else Launches++;
				s.Shoved( Vector3.Up * b.X + (c.GlobalPosition - a).Flat().SafeNormal() * b.Y );
				s.Juice?.Shake( b.Z > 0.5f ? 0.6f : 0.3f );
				break;
			case Kind.Pancake:
				Sfx.Play( "team_squash", body, 0.9f, Rng.Float( 0.92f, 1.06f ) );
				PinballPopup.Show( body + Vector3.Up * 0.9f, "PANCAKE!", ChefFx.Apron, 0.9f );
				if ( c.GetNodeOrNull<PlayerRig>( "PlayerRig" ) is { } rig ) { rig.Pancake( PancakeTime ); Squashed++; }
				if ( !mine ) break;
				Pancakes++;
				c.StunLeft = MathF.Max( c.StunLeft, PancakeStun );
				c.Velocity = c.Velocity with { X = 0f, Z = 0f };
				s.Juice?.Shake( 0.5f );
				Controls.Rumble( 0.5f );
				break;
			case Kind.Fastball:
				Sfx.Play( "cannon_fire", body, 0.8f, 0.9f );
				Sfx.Play( "team_fling", body, 0.9f, 1.15f );
				PinballPopup.Show( body + Vector3.Up * 0.9f, "FASTBALL!", new Color( 1f, 0.8f, 0.3f ), 0.9f );
				if ( !mine ) break;
				Fastballs++;
				s.Shoved( a );
				s.Juice?.Shake( 0.7f );
				Controls.Rumble( 0.7f );
				break;
			case Kind.Siphon:
			{
				// a: where on the body (local to the robot), b: the siphoner's peer id in two halves.
				Sfx.Play( "kraken_suck", body, 0.8f, 0.8f );
				PinballPopup.Show( body + Vector3.Up * 0.9f, "SLURP!", SiphonFx.Blood, 0.8f );
				var siphoner = PlayerSurvivor.OfPeer( ((long)b.X << 16) | (long)b.Y );
				TeamSucker.Stick( s, siphoner, a );
				if ( mine ) Siphoned++;
				break;
			}
			case Kind.Refuel:
			{
				// The siphoner's own machine: f darts of ammo for its Siphon Gun.
				if ( !mine ) break;
				var gun = c.GetNodeOrNull<WeaponInventory>( "WeaponInventory" )?.Weapons.FirstOrDefault( w => w.Siphon );
				if ( gun is null || f < 1f ) break;
				gun.AddAmmo( (int)f );
				Refuelled += (int)f;
				PinballPopup.Show( body + Vector3.Up * 1.4f, $"+{(int)f} AMMO", SiphonFx.Blood, 0.7f );
				break;
			}
		}
		if ( AutoTest.Requested && mine ) GD.Print( $"[autotest] teamplay: {c.Name} got {kind}" );
	}

	/// <summary> Throws this machine's robot in an arc to land on `to` in about `time` seconds. </summary>
	static void Lob( PlayerSurvivor me, Vector3 to, float time )
	{
		var c = me.Controller;
		time = MathF.Max( 0.2f, time );
		var g = me.Downed ? c.Gravity : c.Gravity * c.GravityScale;
		var v = (to - c.GlobalPosition) / time + Vector3.Up * (0.5f * g * time);
		me.Shoved( v );
	}

	// ---- What each tool does (called on the tool owner's machine) ----

	/// <summary> The harpoon (or a Whiplash hook) caught teammate `s`: reeled in to just in front of `owner`. </summary>
	public static void Yank( PlayerController owner, PlayerSurvivor s )
	{
		if ( !Runs( owner ) || !Mate( owner, s ) ) return;
		var ahead = (-owner.EyeTransform.Basis.Z).Flat().SafeNormal();
		var to = owner.GlobalPosition + ahead * 1.4f + Vector3.Up * 0.2f;
		Send( s, Kind.Lob, to, Vector3.Zero, MathX.Clamp( s.Controller.GlobalPosition.DistanceTo( to ) / 16f, 0.35f, 0.8f ) );
	}

	/// <summary> Whiplash: teammate `s` thrown to land on the slam at `meet` in `time`. </summary>
	public static void ThrowInto( PlayerController owner, PlayerSurvivor s, Vector3 meet, float time )
	{
		if ( !Runs( owner ) || !Mate( owner, s ) ) return;
		Send( s, Kind.Lob, meet, Vector3.Right, time );
	}

	/// <summary> A burst at `from` throws every teammate of `owner` within `reach` up (and `outward`). </summary>
	public static void Burst( PlayerController owner, Vector3 from, float reach, float up, float outward )
	{
		if ( !Runs( owner ) ) return;
		foreach ( var s in PlayerSurvivor.All )
			if ( Mate( owner, s ) && Body( s ).DistanceTo( from ) < reach ) Send( s, Kind.Launch, from, new Vector3( up, outward, 0f ) );
	}

	/// <summary> A pop bumper of `owner`'s at `from` pops a teammate in `reach` off it (each at most every `BumpRehit`). </summary>
	public static void Bumper( PlayerController owner, Vector3 top, Vector3 from, float reach, float speed )
	{
		if ( !Runs( owner ) ) return;
		foreach ( var s in PlayerSurvivor.All )
		{
			if ( !Mate( owner, s ) || Body( s ).DistanceTo( top ) > reach ) continue;
			if ( lastBump.TryGetValue( s, out var at ) && Clock.Real - at < BumpRehit ) continue;
			lastBump[s] = Clock.Real;
			Send( s, Kind.Bump, from, Vector3.Zero, speed );
		}
	}

	/// <summary> The Eel's arc reached teammate `s` from `from` (each at most every `ZapCooldown`). </summary>
	public static void Zap( PlayerController owner, PlayerSurvivor s, Vector3 from )
	{
		if ( !Runs( owner ) || !Mate( owner, s ) ) return;
		if ( lastZap.TryGetValue( s, out var at ) && Clock.Real - at < ZapCooldown ) return;
		lastZap[s] = Clock.Real;
		Send( s, Kind.Zap, from );
	}

	/// <summary> Rocket-Bot's rocket burst at `at`: teammates in it are thrown like the rocket jump (never hurt). </summary>
	public static void Rocket( PlayerController owner, Vector3 at )
	{
		if ( !Runs( owner ) ) return;
		foreach ( var s in PlayerSurvivor.All )
		{
			if ( !Mate( owner, s ) || s.Controller == owner ) continue;
			var d = Body( s ).DistanceTo( at );
			if ( d >= RocketFx.Radius ) continue;
			var strength = RocketFx.JumpSpeed * (d <= RocketFx.FullJumpWithin ? 1f : 1f - (d - RocketFx.FullJumpWithin) / (RocketFx.Radius - RocketFx.FullJumpWithin));
			var away = (Body( s ) - at).SafeNormal();
			if ( away.LengthSquared() < 0.01f ) away = Vector3.Up;
			away = (away + Vector3.Up * 0.35f).Normalized();
			Send( s, Kind.Launch, at, new Vector3( MathF.Max( 0f, away.Y ) * strength + 2f, away.Flat().Length() * strength, 1f ) );
		}
	}

	/// <summary> Chef-Bot's mallet came down: a teammate in the blow (in reach, in front) is squashed flat. </summary>
	public static void Mallet( PlayerController owner, float reach, float arcDegrees )
	{
		if ( !Runs( owner ) ) return;
		var eye = owner.EyeTransform.Origin;
		var ahead = (-owner.EyeTransform.Basis.Z).Flat().SafeNormal();
		var cos = MathF.Cos( MathX.Rad( MathF.Max( 20f, arcDegrees * 0.5f ) ) );
		foreach ( var s in PlayerSurvivor.All )
		{
			if ( !Mate( owner, s ) || s.Controller == owner ) continue;
			var to = (Body( s ) - eye).Flat();
			var d = to.Length();
			if ( d > reach + 0.6f || (d > 0.4f && to.Dot( ahead ) / d < cos) ) continue;
			Send( s, Kind.Pancake, Vector3.Zero );
		}
	}

	/// <summary>
	/// Captain-Bot's cannon: a teammate at its mouth (within `LoadReach` in front) is fired instead of the chain shot
	/// (fastball special). True when one was: the ball stays in the gun.
	/// </summary>
	public static bool Fastball( PlayerController owner, Vector3 aim )
	{
		if ( !Runs( owner ) ) return false;
		var ahead = aim.Flat().SafeNormal();
		foreach ( var s in PlayerSurvivor.All )
		{
			if ( !Mate( owner, s ) || s.Controller == owner ) continue;
			var to = (s.Controller.GlobalPosition - owner.GlobalPosition).Flat();
			var d = to.Length();
			if ( d > LoadReach || (d > 0.3f && to.Dot( ahead ) / d < 0.5f) ) continue;
			Send( s, Kind.Fastball, aim * FastballSpeed + Vector3.Up * FastballUp );
			return true;
		}
		return false;
	}

	/// <summary> Kraken-Bot's sucker dart hit teammate `s` at `at`: a sucker goes on them (`TeamSucker`). </summary>
	public static void Siphon( PlayerController owner, PlayerSurvivor s, Vector3 at )
	{
		if ( !Runs( owner ) || !Mate( owner, s ) || s.Controller == owner ) return;
		var peer = owner.NetPeer;
		Send( s, Kind.Siphon, s.Controller.GlobalTransform.AffineInverse() * at, new Vector3( peer >> 16, peer & 0xFFFF, 0f ) );
	}

	/// <summary> A copy of a Captain-Bot firing: is a teammate at its mouth (its own machine fires them, not a ball)? </summary>
	public static bool Loaded( PlayerController owner, Vector3 aim )
	{
		var ahead = aim.Flat().SafeNormal();
		foreach ( var s in PlayerSurvivor.All )
		{
			if ( !Mate( owner, s ) || s.Controller == owner ) continue;
			var to = (s.Controller.GlobalPosition - owner.GlobalPosition).Flat();
			var d = to.Length();
			if ( d <= LoadReach && (d <= 0.3f || to.Dot( ahead ) / d >= 0.5f) ) return true;
		}
		return false;
	}

	// ---- Worked out on the teammate's own machine ----

	static readonly Dictionary<PlayerSurvivor, (Vector3 At, Vector3 Velocity)> tracked = new();
	static bool surfing;

	/// <summary>
	/// Each frame, this machine's robot: riding a Trident-Bot teammate's surge if it stands just behind (or beside) one as
	/// it goes. Read from where the copies are, so it needs nothing sent.
	/// </summary>
	public static void Surf( PlayerSurvivor me, float dt )
	{
		if ( dt <= 0f ) return;
		var c = me.Controller;
		PlayerSurvivor ride = null;
		Vector3 rideVelocity = default;
		foreach ( var s in PlayerSurvivor.All )
		{
			if ( s == me || s.Controller is null || !GodotObject.IsInstanceValid( s.Controller ) ) continue;
			var at = s.Controller.GlobalPosition;
			var v = tracked.TryGetValue( s, out var was ) ? was.Velocity.Lerp( (at - was.At) / dt, 0.5f ) : Vector3.Zero;
			if ( was.At.DistanceTo( at ) > 8f ) v = Vector3.Zero;   // a teleport, not a surge
			tracked[s] = (at, v);
			if ( ride is not null || !s.IsAlive || s.Controller.Robot != RobotClass.TridentBot || me.Downed || me.CarriedBy is not null || !me.IsAlive ) continue;
			var flat = v.Flat();
			var speed = flat.Length();
			if ( speed < (surfing ? SurfSpeed * 0.55f : SurfSpeed) ) continue;
			var dir = flat / speed;
			var rel = (c.GlobalPosition - at).Flat();
			var along = rel.Dot( dir );
			var side = (rel - dir * along).Length();
			if ( along > 0.8f || along < -SurfBehind || side > SurfSide || MathF.Abs( c.GlobalPosition.Y - at.Y ) > 2f ) continue;
			ride = s;
			rideVelocity = v;
		}
		if ( ride is null ) { surfing = false; return; }
		if ( !surfing )
		{
			surfing = true;
			Surfs++;
			Sfx.Play( "team_fling", Body( me ), 0.7f, 1.1f );
			if ( AutoTest.Requested ) GD.Print( $"[autotest] teamplay: {c.Name} surfing {ride.Controller.Name}'s surge" );
		}
		// Drawn along in its wake: its speed, and pulled onto a spot just behind it, a little up.
		var dir2 = rideVelocity.Flat().SafeNormal();
		var slot = ride.Controller.GlobalPosition - dir2 * 1.3f + Vector3.Up * 0.3f;
		c.PreventGrounding( 0.1f );
		c.Velocity = rideVelocity + (slot - c.GlobalPosition) * 6f;
	}

	/// <summary> A little crackle of light on a robot. </summary>
	public static void Sparks( Vector3 at, Color colour )
	{
		for ( var i = 0; i < 6; i++ )
			GpuFx.SandPuff( at + Rng.InSphere( 0.35f ), Rng.OnSphere() * Rng.Float( 2f, 5f ), colour with { A = 0.9f }, Rng.Float( 2f, 4f ), 0.25f );
	}
}

/// <summary>
/// A Kraken-Bot's sucker on a teammate (`TeamPlay.Siphon`, every machine): a cup stuck on their body with a red pulse
/// running down it for `SiphonTime`. On the teammate's own machine it drains their health (never below `SiphonFloor`)
/// and sends what it took back to the siphoner as Siphon Gun ammo (`Kind.Refuel`, a dart per `HealthPerDart`).
/// </summary>
public partial class TeamSucker : Node3D
{
	PlayerSurvivor victim, siphoner;
	float age, tick, owed;
	MeshInstance3D pulse, hose;
	static SphereMesh cupMesh, pulseMesh;
	static CylinderMesh stalkMesh, hoseMesh;
	static StandardMaterial3D glow;

	public static void Stick( PlayerSurvivor victim, PlayerSurvivor siphoner, Vector3 local )
	{
		var c = victim.Controller;
		var t = new TeamSucker { Name = "Team Sucker", victim = victim, siphoner = siphoner };
		c.AddChild( t );
		// On the body's surface, pointing out from its middle.
		var at = c.GlobalTransform * local;
		var middle = TeamPlay.Body( victim );
		var outward = (at - middle).SafeNormal();
		if ( outward == Vector3.Zero ) outward = Vector3.Back;
		t.GlobalPosition = middle + outward * 0.32f;
		t.GlobalBasis = Basis.LookingAt( outward, MathF.Abs( outward.Y ) > 0.95f ? Vector3.Forward : Vector3.Up );
		cupMesh ??= new SphereMesh { Radius = 0.12f, Height = 0.13f, RadialSegments = 12, Rings = 4 };
		stalkMesh ??= new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.05f, Height = 0.5f, RadialSegments = 8, Rings = 1 };
		pulseMesh ??= new SphereMesh { Radius = 0.06f, Height = 0.12f, RadialSegments = 8, Rings = 4 };
		hoseMesh ??= new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 1f, RadialSegments = 6, Rings = 1 };
		glow ??= new StandardMaterial3D { AlbedoColor = SiphonFx.Blood, EmissionEnabled = true, Emission = SiphonFx.Blood, EmissionEnergyMultiplier = 2.5f, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
		t.AddChild( new MeshInstance3D { Mesh = cupMesh, MaterialOverride = KrakenModels.Pale, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		t.AddChild( new MeshInstance3D { Mesh = stalkMesh, MaterialOverride = KrakenModels.Hide, Position = new Vector3( 0f, 0f, -0.28f ), Rotation = new Vector3( MathF.PI * 0.5f, 0f, 0f ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off } );
		t.pulse = new MeshInstance3D { Mesh = pulseMesh, MaterialOverride = glow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		t.AddChild( t.pulse );
		// A red hose back to the Kraken-Bot, so everyone can see who is draining whom.
		t.hose = new MeshInstance3D { Mesh = hoseMesh, MaterialOverride = glow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
		t.AddChild( t.hose );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		age += dt;
		var gone = victim is null || !IsInstanceValid( victim ) || victim.Health is null || victim.Health.IsDead || victim.Downed;
		if ( age >= TeamPlay.SiphonTime || gone ) { Pay( true ); QueueFree(); return; }
		// The pulse runs out along the stalk, toward the Kraken-Bot.
		var p = (age * 2.5f) % 1f;
		pulse.Position = new Vector3( 0f, 0f, -0.06f - 0.5f * p );
		pulse.Scale = Vector3.One * (1f - 0.5f * p);
		Hose( p );
		if ( victim.Controller.IsRemote ) return;
		// The teammate's own machine drains it.
		tick -= dt;
		if ( tick > 0f ) return;
		tick += 0.25f;
		var h = victim.Health;
		var floor = h.MaxHealth * TeamPlay.SiphonFloor;
		var take = MathF.Min( TeamPlay.SiphonDrain * 0.25f, MathF.Max( 0f, h.Current - floor ) );
		if ( take <= 0f ) return;
		h.Current -= take;
		TeamPlay.SiphonedHealth += take;
		owed += take;
		victim.Juice?.Shake( 0.04f );
		Pay( false );
	}

	/// <summary> The hose from the stalk's end to the siphoner's chest (hidden when they are far apart). </summary>
	void Hose( float p )
	{
		var a = GlobalTransform * new Vector3( 0f, 0f, -0.53f );
		var b = siphoner is not null && IsInstanceValid( siphoner ) && siphoner.Controller is not null ? siphoner.Controller.GlobalPosition + Vector3.Up * 1.1f : a;
		var d = a.DistanceTo( b );
		hose.Visible = d > 0.3f && d < 30f;
		if ( !hose.Visible ) return;
		var dir = (b - a) / d;
		var basis = Basis.LookingAt( dir, MathF.Abs( dir.Y ) > 0.95f ? Vector3.Forward : Vector3.Up ) * Basis.FromEuler( new Vector3( MathF.PI * 0.5f, 0f, 0f ) );
		// It swells in a gulp travelling down it.
		var w = 1f + 0.6f * MathF.Max( 0f, MathF.Sin( p * MathF.Tau ) );
		hose.GlobalTransform = new Transform3D( basis * Basis.FromScale( new Vector3( w, d, w ) ), (a + b) * 0.5f );
	}

	/// <summary> Sends the siphoner its ammo for the health taken (whole darts; the rest at the end, rounded up). </summary>
	void Pay( bool last )
	{
		if ( victim?.Controller is not { IsRemote: false } || siphoner is null || !IsInstanceValid( siphoner ) ) return;
		var darts = last ? MathF.Ceiling( owed / TeamPlay.HealthPerDart - 0.01f ) : MathF.Floor( owed / TeamPlay.HealthPerDart );
		if ( darts < 1f ) return;
		owed = MathF.Max( 0f, owed - darts * TeamPlay.HealthPerDart );
		TeamPlay.Send( siphoner, TeamPlay.Kind.Refuel, Vector3.Zero, Vector3.Zero, darts );
	}
}
