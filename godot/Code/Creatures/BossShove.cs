using Godot;

/// <summary>
/// Every boss's "get off me" (user's ask 12/4: melee robots could stand in a boss and hit it forever). A player who
/// stays within <see cref="CloseRange"/> of a boss's body for <see cref="CloseFor"/> seconds (time away counts back
/// down) makes it wind up (<see cref="WindUp"/>: a low rising rumble and a small ring at its feet), then blast out: a
/// fast shock ring, and every player within <see cref="BlastRadius"/> of its body is hurt and thrown back and up. Then
/// it rests for <see cref="Cooldown"/>. Host side (WaveDirector steps it); the throw reaches a joiner through its robot's
/// velocity like any other shove, and the host sends the wind-up and blast (`Net.SendBossShove`) so a joiner's puppet
/// boss plays the same sounds and rings (look only, damage 0). Tests `--bossshove`, `--nettest`.
/// </summary>
public static class BossShove
{
	public const float CloseRange = 5.5f /* 12/6: was 4.5 */, CloseFor = 4f /* 12/6: was 6 */, AwayDrain = 0.5f /* time away counts down at half speed (12/6) */, WindUp = 0.9f /* 12/6: was 0.6, easier to read */,
		BlastRadius = 8f /* was 7 */, Damage = 20f, Throw = 22f /* 12/6: was 14 */, Lift = 8f /* was 5 */, Cooldown = 7f, CheckEvery = 0.1f;

	sealed class State
	{
		public readonly Dictionary<PlayerSurvivor, float> Close = new();
		public float Rest, Winding = -1f;
	}

	static readonly Dictionary<Creature, State> states = new();
	static readonly List<Creature> gone = new();
	static readonly List<PlayerSurvivor> near = new();
	static readonly List<Creature> due = new();
	static float clock;
	/// <summary> Off under `--autotest` (other boss tests park the robot by a boss) unless `--bossshove`. </summary>
	public static bool Enabled = !AutoTest.Requested || OS.GetCmdlineUserArgs().Contains( "--bossshove" );

	/// <summary> Tests: how many blasts and players thrown; wind-ups and blasts a joiner's puppet bosses showed. </summary>
	public static int Blasts, Thrown, PuppetWarns, PuppetBlasts;

	public static void Step( float dt )
	{
		clock += dt;
		due.Clear();
		// Winding up and resting go on every frame; who is close is checked every `CheckEvery`.
		var check = clock >= CheckEvery;
		var step = check ? clock : 0f;
		if ( check ) clock = 0f;
		foreach ( var c in Creature.Everyone )
		{
			if ( !GodotObject.IsInstanceValid( c ) || c.IsDead || c.Puppet || !HookFx.IsBoss( c ) ) continue;
			if ( !states.TryGetValue( c, out var s ) ) states[c] = s = new State();
			s.Rest -= dt;
			if ( s.Winding >= 0f )
			{
				s.Winding += dt;
				if ( s.Winding >= WindUp ) due.Add( c );
				continue;
			}
			if ( !check || !Enabled || DevFlags.FreezeEnemies || c.BrainOff ) continue;
			var trigger = false;
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( p is null || !GodotObject.IsInstanceValid( p ) || !p.IsAlive ) { if ( p is not null ) s.Close.Remove( p ); continue; }
				var feet = p.RealPosition + Vector3.Up * 0.9f;
				var close = SkillFx.NearestPart( c, feet ).DistanceTo( feet ) <= CloseRange;
				s.Close.TryGetValue( p, out var t );
				t = close ? t + step : MathF.Max( 0f, t - step * AwayDrain );
				s.Close[p] = t;
				if ( t >= CloseFor ) trigger = true;
			}
			if ( trigger && s.Rest <= 0f ) Begin( c, s );
		}
		// Blasts after the scan (a blast can down a player, and so change the lists).
		foreach ( var c in due ) if ( GodotObject.IsInstanceValid( c ) && !c.IsDead && states.TryGetValue( c, out var s ) ) Blast( c, s );
		// Forget bosses that are gone.
		if ( check )
		{
			gone.Clear();
			foreach ( var c in states.Keys ) if ( !GodotObject.IsInstanceValid( c ) || c.IsDead ) gone.Add( c );
			foreach ( var c in gone ) states.Remove( c );
		}
	}

	/// <summary> Tests: wind up now, however close anyone is (the blast still follows `WindUp` later). </summary>
	public static void Force( Creature c )
	{
		if ( !states.TryGetValue( c, out var s ) ) states[c] = s = new State();
		if ( s.Winding < 0f ) Begin( c, s );
	}

	static void Begin( Creature c, State s )
	{
		s.Winding = 0f;
		ShowWarn( c );
		if ( Net.IsHost ) Net.Instance?.SendBossShove( c.NetId, false );
	}

	static void ShowWarn( Creature c )
	{
		// 12/6 (user: couldn't tell it went off): louder, a slow ring out to the reach and a quicker one inside it,
		// and the screen of a robot in reach rumbles.
		Sfx.Play( "boss_shove_warn", c.GlobalPosition, 1.4f, Rng.Float( 0.95f, 1.05f ) );
		var scene = c.GetTree().CurrentScene;
		ShockRing.Send( scene, c.GlobalPosition, CloseRange / WindUp, CloseRange, 0f, 0f, c );
		ShockRing.Send( scene, c.GlobalPosition, 3.5f, 2.5f, 0f, 0f, c );
		if ( InReach( c, PlayerSurvivor.Local ) ) PlayerSurvivor.Local.Juice?.Shake( 0.35f );
	}

	static void ShowBlast( Creature c )
	{
		Sfx.Play( "boss_shove", c.GlobalPosition, 1.5f, Rng.Float( 0.92f, 1.04f ) );
		var scene = c.GetTree().CurrentScene;
		ShockRing.Send( scene, c.GlobalPosition, 30f, BlastRadius + 3f, 0f, 0f, c ).FromCentre = true;
		ShockRing.Send( scene, c.GlobalPosition, 14f, BlastRadius + 1f, 0f, 0f, c, sand: true );
		if ( InReach( c, PlayerSurvivor.Local ) ) { PlayerSurvivor.Local.Juice?.Shake( 1.1f ); PlayerSurvivor.Local.Juice?.KickFov( 12f ); }
	}

	static bool InReach( Creature c, PlayerSurvivor p )
	{
		if ( p is null || !GodotObject.IsInstanceValid( p ) || !p.IsAlive ) return false;
		var feet = p.RealPosition + Vector3.Up * 0.9f;
		return SkillFx.NearestPart( c, feet ).DistanceTo( feet ) <= BlastRadius;
	}

	/// <summary> A joiner: the host's boss wound up or blasted; play it on the puppet (look and sound only). </summary>
	public static void ShowNet( Creature c, bool blast )
	{
		if ( !GodotObject.IsInstanceValid( c ) || c.IsDead || !c.IsInsideTree() ) return;
		if ( blast ) { PuppetBlasts++; ShowBlast( c ); }
		else { PuppetWarns++; ShowWarn( c ); }
	}

	static void Blast( Creature c, State s )
	{
		s.Winding = -1f;
		s.Rest = Cooldown;
		s.Close.Clear();
		Blasts++;
		ShowBlast( c );
		if ( Net.IsHost ) Net.Instance?.SendBossShove( c.NetId, true );
		near.Clear();
		foreach ( var p in PlayerSurvivor.All )
			if ( p is not null && GodotObject.IsInstanceValid( p ) && p.IsAlive && p.Controller is not null ) near.Add( p );
		foreach ( var p in near )
		{
			var feet = p.RealPosition + Vector3.Up * 0.9f;
			var from = SkillFx.NearestPart( c, feet );
			if ( from.DistanceTo( feet ) > BlastRadius ) continue;
			Thrown++;
			var away = (feet - from).Flat().SafeNormal();
			if ( away == Vector3.Zero ) away = (feet - c.GlobalPosition).Flat().SafeNormal();
			if ( away == Vector3.Zero ) away = Vector3.Forward;
			p.Health?.OnDamage( new DamageInfo { Damage = Damage, Attacker = c, Position = feet, Origin = from } );
			var ctl = p.Controller;
			if ( ctl.Scripted ) continue;
			// Lifted off the sand so the ground's friction doesn't eat the throw (12/6: it barely moved a robot), and
			// whatever speed it had into the boss is cancelled first.
			var into = MathF.Min( 0f, ctl.Velocity.Dot( away ) );
			var up = MathF.Max( 0f, Lift - MathF.Max( 0f, ctl.Velocity.Y ) );
			DeepDiver.Knock( ctl, away * (Throw - into) + Vector3.Up * up );
		}
	}
}
