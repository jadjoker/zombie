using Godot;

/// <summary>
/// The glow bulbs: a living hazard drifting over the sea floor (the clutter pass). (The star ferns were removed on the
/// user's ask.)
/// - Glow bulbs drift about in small schools. A player who comes within <see cref="PuffRadius"/> sets one off: it puffs
///   up, flashing faster and faster, and after <see cref="PuffTime"/> it bursts, hurting players within
///   <see cref="BlastRadius"/> and any enemies there. A shot bursts it at once (no warning), for <see cref="BulbPoints"/>,
///   so shooting one beside a crowd of enemies is a trick worth knowing. About one in <see cref="GoldEvery"/> is gold:
///   worth more and drops a pickup. A burst bulb grows back after <see cref="RegrowAfter"/>.
/// Colours keep off the enemies' neon green: teal and violet, gold for the rare bulbs. Metres.
/// </summary>
public partial class AlienFloaters : Node3D
{
	public const float PuffRadius = 3.5f, PuffTime = 0.9f, BlastRadius = 3.2f, BlastDamage = 20f, BlastCreatureDamage = 80f, RegrowAfter = 45f;
	public const int BulbPoints = 25, GoldPoints = 150, GoldEvery = 40;
	/// <summary> Seconds after a burst hurts a player in which no other burst can (a school going off hurts once). </summary>
	public const float BlastGrace = 0.8f;
	readonly Dictionary<PlayerSurvivor, double> lastBlastHit = new();
	/// <summary> Tests: bulbs burst (shot, gold among them, set off by walking up). </summary>
	public static int Popped, GoldPopped, Puffed;

	internal sealed class School
	{
		public Vector3 Home;
		public float Phase, Rate, Wander;
	}

	internal sealed class Floater
	{
		public Node3D Node;
		public School School;
		public Vector3 Offset;
		public float Phase, Bob, Rate, Spin, Size;
		public bool Gold, IsPopped, Puffing;
		public TimeSince SincePopped, SincePuff;
		public GlowBulb Body;
		public MeshInstance3D Bulb;
		public Material BulbLook;
		public OmniLight3D Light;
		/// <summary> Where it was put last frame (read back from here, not from the engine, every frame). </summary>
		public Vector3? At;
		/// <summary> Shoved off its drift by a stir (SeaStir), drawn back on a soft spring. </summary>
		public Vector3 Push, PushVelocity;
		/// <summary> The same number on every machine (from where it was first put): online bursts are sent by it. </summary>
		public int Key;
		public int Regrows;
	}

	/// <summary> The bulbs in the level now (online, a burst sent from another machine finds its bulb here). </summary>
	public static AlienFloaters Current { get; private set; }
	readonly Dictionary<int, Floater> byKey = new();
	public override void _EnterTree() => Current = this;
	public override void _ExitTree() { if ( Current == this ) Current = null; }

	// A fixed hash (HashCode is seeded afresh in every process, so it differs between machines).
	static int Mix( int a, int b ) { unchecked { var h = (uint)a * 0x9E3779B1u ^ (uint)b; h ^= h >> 15; h *= 0x85EBCA77u; h ^= h >> 13; return (int)h; } }
	static int KeyOf( Vector3 at ) => Mix( Mix( (int)MathF.Round( at.X * 50f ), (int)MathF.Round( at.Y * 50f ) ), (int)MathF.Round( at.Z * 50f ) );

	/// <summary> Gold or not: the same answer on every machine for a bulb's key and how often it grew back. </summary>
	static bool GoldRoll( int key, int regrows ) => (uint)Mix( Mix( key, regrows ), 9091 ) % GoldEvery == 0;

	/// <summary> Online: another machine burst this bulb (shot it, or a robot set it off there). </summary>
	/// <summary> Tests: the bulb with the lowest key (the same one on every machine), bursting it, and where it is. </summary>
	public int TestFirstKey => byKey.Count > 0 ? byKey.Keys.Min() : 0;
	public void TestBurst( int key ) { if ( byKey.TryGetValue( key, out var f ) ) Burst( f, null ); }
	public bool TestPopped( int key ) => byKey.TryGetValue( key, out var f ) && f.IsPopped;
	public Vector3 TestAt( int key ) => byKey.TryGetValue( key, out var f ) ? f.Node.GlobalPosition : Vector3.Zero;

	public static void BurstNet( int key, PlayerController by )
	{
		if ( Current is { } floaters && floaters.byKey.TryGetValue( key, out var f ) ) floaters.Burst( f, by, fromNet: true );
	}

	int seenStir = SeaStir.Seq;
	/// <summary> Tests: the furthest any bulb is shoved from its drift. </summary>
	public float MaxPush { get { var m = 0f; foreach ( var f in all ) m = MathF.Max( m, f.Push.Length() ); return m; } }

	readonly List<Floater> all = new();
	public int Count => all.Count;
	/// <summary> Tests: the bulbs that are out, where they are. </summary>
	public IEnumerable<Node3D> Bulbs => all.Where( f => !f.IsPopped ).Select( f => f.Node );

	static StandardMaterial3D Glow( Color c, float energy )
	{
		var m = new StandardMaterial3D { AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = energy, Roughness = 0.3f, RimEnabled = true, Rim = 0.5f };
		m.SetMeta( "no_caustics", true );
		return m;
	}
	static StandardMaterial3D Frond( Color c ) => new()
	{
		AlbedoColor = c, Roughness = 0.45f, RimEnabled = true, Rim = 0.6f, RimTint = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		// Out of the way up close: anything within reach of the camera dithers away.
		DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither, DistanceFadeMinDistance = 0.6f, DistanceFadeMaxDistance = 2f,
	};

	static readonly StandardMaterial3D[] BulbGlow = { Glow( new Color( 0.25f, 0.85f, 0.85f ), 1.5f ), Glow( new Color( 0.62f, 0.38f, 1f ), 1.5f ), Glow( new Color( 0.35f, 0.6f, 1f ), 1.4f ) };
	static readonly StandardMaterial3D GoldGlow = Glow( new Color( 1f, 0.78f, 0.25f ), 2.6f );
	/// <summary> The warning flash of a bulb about to burst. </summary>
	static readonly StandardMaterial3D Hot = Glow( new Color( 1f, 0.92f, 0.85f ), 4f );
	static readonly StandardMaterial3D[] Fronds = { Frond( new Color( 0.03f, 0.03f, 0.05f ) ), Frond( new Color( 0.2f, 0.06f, 0.3f ) ), Frond( new Color( 0.04f, 0.1f, 0.12f ) ) };

	MeshInstance3D Part( Node3D node, Mesh mesh, Material material, Vector3 position, Basis basis )
	{
		var m = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
		node.AddChild( m );
		m.Transform = new Transform3D( basis, position );
		return m;
	}

	/// <summary> A school of bulbs drifting together round a spot. </summary>
	public void SpawnSchool( Random random, Vector3 centre, int count )
	{
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		var school = new School { Home = centre, Phase = R( 0f, MathF.Tau ), Rate = R( 0.04f, 0.09f ), Wander = R( 1.5f, 3.5f ) };
		for ( var i = 0; i < count; i++ )
			AddBulb( random, school, new Vector3( R( -2.5f, 2.5f ), R( -0.8f, 1.2f ), R( -2.5f, 2.5f ) ) );
	}

	/// <summary> One bulb at a spot (a school of one). Kept for the wreck's rooms and older callers. </summary>
	public void Spawn( Random random, Vector3 at, float? ground = null ) =>
		AddBulb( random, new School { Home = at, Phase = (float)random.NextDouble() * MathF.Tau, Rate = 0.06f, Wander = 0.6f }, Vector3.Zero );

	void AddBulb( Random random, School school, Vector3 offset )
	{
		float R( float a, float b ) => a + (float)random.NextDouble() * (b - a);
		var node = new Node3D { Name = "Floater" };
		AddChild( node );
		node.GlobalPosition = school.Home + offset;
		var size = R( 0.16f, 0.28f );
		var frond = Fronds[random.Next( Fronds.Length )];
		// A glowing bulb under a dark cap, with a few short wisps trailing (no long legs: they read as enemies).
		var look = BulbGlow[random.Next( BulbGlow.Length )];
		var bulb = Part( node, new SphereMesh { Radius = size, Height = size * 2.2f, RadialSegments = 12, Rings = 7 }, look, Vector3.Zero, Basis.Identity );
		Part( node, new SphereMesh { Radius = size * 1.15f, Height = size * 1.1f, RadialSegments = 12, Rings = 5, IsHemisphere = true }, frond, Vector3.Up * size * 0.35f, Basis.Identity );
		for ( var i = random.Next( 3, 5 ); i > 0; i-- )
		{
			var len = R( 0.25f, 0.6f ) * (size / 0.22f);
			var a = R( 0f, MathF.Tau );
			var tilt = new Basis( new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) ), R( 0.05f, 0.3f ) );
			Part( node, new CylinderMesh { TopRadius = size * 0.1f, BottomRadius = 0.006f, Height = len, RadialSegments = 4, Rings = 1 }, frond, tilt * (Vector3.Down * (size * 0.6f + len * 0.5f)), tilt );
		}
		var body = new GlowBulb { Name = "Bulb Body", Owner2 = this, CollisionLayer = Layers.Creature, CollisionMask = 0 };
		body.AddChild( new CollisionShape3D { Shape = new SphereShape3D { Radius = size * 1.4f } } );
		node.AddChild( body );
		var f = new Floater
		{
			Node = node, School = school, Offset = offset, Phase = R( 0f, MathF.Tau ), Bob = R( 0.15f, 0.4f ), Rate = R( 0.3f, 0.6f ),
			Spin = R( -0.4f, 0.4f ), Size = size, Body = body, Bulb = bulb, BulbLook = look,
		};
		body.Floater = f;
		random.Next( GoldEvery );   // (was the gold roll: kept so the layout drawn after it doesn't move)
		f.Key = KeyOf( school.Home + offset );
		// Now and then it is no bulb at all, the same one on every machine (the host lays the octopus, joiners get its
		// puppet). Decided after the bulb's draws: a host-only roll used to skip them and move every bulb after it.
		if ( (uint)Mix( f.Key, 4242 ) % 100000u < MimicOctopus.Chance * 100000f )
		{
			var at = school.Home + offset;
			RemoveChild( node );
			node.QueueFree();
			if ( !Net.IsClient && GetTree()?.CurrentScene is Node3D level )
			{
				var floor = Sculpt.FloorBelow( this, at, 30f );
				MimicOctopus.Disguised( level, at with { Y = floor }, MimicOctopus.Disguise.Bulb, MathX.Clamp( at.Y - floor, 1f, 3f ) );
			}
			return;
		}
		while ( byKey.ContainsKey( f.Key ) ) f.Key++;
		byKey[f.Key] = f;
		Gild( f, GoldRoll( f.Key, 0 ) );
		all.Add( f );
	}

	/// <summary> Tests: the nearest bulb that is out, made gold or plain. </summary>
	public Node3D NearestBulb( Vector3 to, bool? gold = null )
	{
		var f = all.Where( x => !x.IsPopped ).OrderBy( x => x.Node.GlobalPosition.DistanceSquaredTo( to ) ).FirstOrDefault();
		if ( f is null ) return null;
		if ( gold is { } g ) Gild( f, g );
		return f.Node;
	}


	/// <summary> Makes a bulb gold (a light of its own, worth more, drops a pickup) or plain again. </summary>
	void Gild( Floater f, bool gold )
	{
		f.Gold = gold;
		if ( gold )
		{
			f.Bulb.MaterialOverride = GoldGlow;
			f.Light ??= new OmniLight3D { LightColor = new Color( 1f, 0.8f, 0.3f ), LightEnergy = 0.9f, OmniRange = 2.5f, ShadowEnabled = false };
			if ( f.Light.GetParent() is null ) f.Node.AddChild( f.Light );
		}
		else
		{
			if ( f.Light is not null ) { f.Light.QueueFree(); f.Light = null; }
			f.Bulb.MaterialOverride = f.BulbLook;
		}
	}

	/// <summary>
	/// After the ground changes (the wreck site, Atlantis): drops the ones where `remove` says, sets the rest at the
	/// same height above the new ground.
	/// </summary>
	public void Resettle( Func<Vector3, bool> remove )
	{
		var schools = new Dictionary<School, Vector3>();
		foreach ( var f in all.ToList() )
		{
			if ( remove( f.School.Home ) ) { f.Node.QueueFree(); all.Remove( f ); byKey.Remove( f.Key ); continue; }
			if ( schools.ContainsKey( f.School ) ) continue;
			var lift = f.School.Home.Y - SeaTerrain.HeightAt( f.School.Home );
			schools[f.School] = f.School.Home with { Y = SeaTerrain.HeightAt( f.School.Home ) + lift };
		}
		foreach ( var (school, home) in schools ) school.Home = home;
		foreach ( var f in all ) f.At = null;   // moved: read again
	}

	/// <summary> A shot found a bulb: it bursts at once, for points (and a pickup if it was gold). </summary>
	internal void Pop( GlowBulb body, Node attacker )
	{
		var shooter = attacker as PlayerController ?? (attacker as PlayerSurvivor)?.Controller;
		if ( shooter is { IsRemote: true } ) return;   // another player's shot: their machine bursts it and tells everyone
		Burst( body.Floater, shooter );
	}

	/// <summary>
	/// A bulb bursts: a blast of light that hurts players and enemies close by. Shot, the shooter gets the points and the
	/// credit for any enemies it hurts; set off by walking up to it, nobody does.
	/// </summary>
	void Burst( Floater f, PlayerController shooter, bool fromNet = false )
	{
		if ( f is null || f.IsPopped ) return;
		// Online every machine bursts it: the others are told (who shot it, so the host can credit the hurt enemies).
		if ( !fromNet && Net.Connected && shooter is not { IsRemote: true } ) Net.Instance?.SendBulb( f.Key, shooter is not null );
		f.IsPopped = true;
		f.Puffing = false;
		f.SincePopped = 0f;
		f.Node.Visible = false;
		f.Body.CollisionLayer = 0;
		var at = f.Node.GlobalPosition;
		AlienBlast.Spawn( GetTree().CurrentScene, at, 0.8f );
		Motes( at, f.Gold ? GoldGlow : f.BulbLook, f.Gold ? 16 : 10 );
		Sfx.Play( "bubble_pop", at, 1f, Rng.Float( 0.7f, 0.9f ) );
		Sfx.Play( "missile_boom", at, 0.45f, Rng.Float( 1.5f, 1.8f ) );
		foreach ( var p in PlayerSurvivor.All )
		{
			// Each machine hurts its own robot (the others' owners have the same burst).
			if ( !p.IsAlive || p.Controller is { IsRemote: true } || (p.RealPosition + Vector3.Up * 1f).DistanceTo( at ) > BlastRadius ) continue;
			// A school going off together hurts once, not once per bulb.
			if ( lastBlastHit.TryGetValue( p, out var when ) && Clock.Now - when < BlastGrace ) continue;
			lastBlastHit[p] = Clock.Now;
			p.Health?.OnDamage( new DamageInfo { Damage = BlastDamage, Attacker = this, Position = at, Origin = at } );
			if ( p.Controller is { } c ) c.Velocity += ((c.GlobalPosition - at).Flat().SafeNormal() + Vector3.Up * 0.4f) * 4f;
		}
		// The enemies: the host's are hurt once, where the burst started (a joiner's own shot asks the host, Net) or on
		// the host when the news comes from a joiner.
		if ( !fromNet ) PlayerPerks.HurtCreatures( at, BlastRadius, BlastCreatureDamage, shooter );
		else if ( Net.IsHost ) { using var counts = NetCreatures.OwnerRuns( shooter ); PlayerPerks.HurtCreatures( at, BlastRadius, BlastCreatureDamage, shooter ); }
		if ( shooter is null ) { Puffed++; return; }
		if ( fromNet ) return;   // the points and any pickup are the shooter's, on their own machine
		Popped++;
		shooter.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.RewardPoints( f.Gold ? GoldPoints : BulbPoints );
		if ( f.Gold )
		{
			GoldPopped++;
			Sfx.Play2D( "buy", 0.6f, 1.5f );
			// A pickup the robot being played can have; ammo if there is none (Vac-Bot).
			if ( RandomPerk() is { } kind ) PerkPickup.DropAt( GetTree().CurrentScene, f.Node, at, kind );
			else AmmoPickup.Drop( f.Node );
		}
	}

	static PerkKind? RandomPerk()
	{
		var total = PlayerPerks.Table.Where( e => PlayerPerks.Drops( e.Kind ) ).Sum( e => e.Chance );
		if ( total <= 0f ) return null;
		var roll = Rng.Float() * total;
		foreach ( var e in PlayerPerks.Table )
		{
			if ( !PlayerPerks.Drops( e.Kind ) ) continue;
			if ( roll < e.Chance ) return e.Kind;
			roll -= e.Chance;
		}
		return null;
	}

	/// <summary> Little glowing motes flying out from a burst, shrinking away. </summary>
	void Motes( Vector3 at, Material material, int count )
	{
		var root = GetTree().CurrentScene;
		for ( var i = 0; i < count; i++ )
		{
			var mote = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.05f, Height = 0.1f, RadialSegments = 6, Rings = 3 }, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
			root.AddChild( mote );
			mote.GlobalPosition = at;
			var tween = mote.CreateTween().SetParallel();
			tween.TweenProperty( mote, "global_position", at + Rng.OnSphere() * Rng.Float( 0.8f, 2f ), 0.5f ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Cubic );
			tween.TweenProperty( mote, "scale", Vector3.One * 0.05f, 0.55f );
			tween.Chain().TweenCallback( Callable.From( mote.QueueFree ) );
		}
	}

	static float Nearest( List<Vector3> players, Vector3 at )
	{
		var best = float.MaxValue;
		foreach ( var p in players ) best = MathF.Min( best, p.DistanceTo( at ) );
		return best;
	}

	// Reused every frame (they were built afresh each frame).
	readonly List<Vector3> chests = new();
	/// <summary> Bulbs this far from every player move every other frame (their drift is slow; nobody can tell). </summary>
	const float FarAway = 45f;
	ulong frames;

	public override void _Process( double delta )
	{
		var t = (float)Net.SharedNow;   // the host's clock online, so the bulbs drift the same on every machine
		frames++;
		chests.Clear();
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( !p.IsAlive ) continue;
			var at = p.Controller.GlobalPosition;
			chests.Add( at + Vector3.Up * 1f );
		}
		var dt = (float)delta;
		var stirs = SeaStir.Recent;
		if ( stirs.Count > 0 && stirs[^1].Seq > seenStir )
		{
			foreach ( var st in stirs )
			{
				if ( st.Seq <= seenStir || st.Strength <= 0f ) continue;
				foreach ( var f in all )
				{
					if ( f.IsPopped || f.At is not { } p ) continue;
					var away = p - st.At;
					var d = away.Length();
					if ( d > st.Radius ) continue;
					f.PushVelocity += (d > 0.01f ? away / d : Vector3.Up) * st.Strength * (1f - d / st.Radius) * 3f;
				}
			}
			seenStir = stirs[^1].Seq;
		}
		for ( var i = 0; i < all.Count; i++ )
		{
			var f = all[i];
			var shoved = f.Push != Vector3.Zero || f.PushVelocity != Vector3.Zero;
			if ( shoved )
			{
				f.PushVelocity += (-f.Push * 0.8f - f.PushVelocity * 1.6f) * dt;
				f.Push += f.PushVelocity * dt;
				if ( f.Push.LengthSquared() < 0.0004f && f.PushVelocity.LengthSquared() < 0.0004f ) f.Push = f.PushVelocity = Vector3.Zero;
			}
			if ( f.IsPopped )
			{
				if ( f.SincePopped < RegrowAfter ) continue;
				// Grows back at home, and maybe gold this time.
				f.IsPopped = false;
				f.Node.Visible = true;
				f.Node.Scale = Vector3.One * 0.05f;
				f.Node.CreateTween().TweenProperty( f.Node, "scale", Vector3.One, 1.2f );
				f.Body.CollisionLayer = Layers.Creature;
				Gild( f, GoldRoll( f.Key, ++f.Regrows ) );
			}

			var s = f.School;
			var a = t * s.Rate + s.Phase;
			var drift = new Vector3( MathF.Cos( a ) * s.Wander, MathF.Sin( a * 1.7f ) * 0.4f, MathF.Sin( a * 0.8f ) * s.Wander );
			var b = t * f.Rate + f.Phase;
			var bob = new Vector3( MathF.Cos( b ) * 0.3f, MathF.Sin( b * 2.1f ) * f.Bob, MathF.Sin( b * 0.9f ) * 0.3f );
			var at = s.Home + drift + f.Offset + bob + f.Push;

			// A player too close sets it off: it swells and flashes, faster and faster, then bursts.
			f.At ??= f.Node.GlobalPosition;
			var nearest = Nearest( chests, f.At.Value );
			if ( !f.Puffing && !shoved && nearest > FarAway && ((frames + (ulong)i) & 3) != 0 ) continue;   // far ones drift in turns (every 4th frame)
			if ( !f.Puffing && nearest < PuffRadius )
			{
				f.Puffing = true;
				f.SincePuff = 0f;
				Sfx.Play( "trident_charge", f.Node.GlobalPosition, 0.5f, 1.6f );
			}
			var scale = 1f;
			if ( f.Puffing )
			{
				var k = MathX.Clamp( (float)f.SincePuff / PuffTime, 0f, 1f );
				scale = 1f + 1.1f * k * k + MathF.Sin( (float)f.SincePuff * 40f ) * 0.08f * k;
				var flashRate = MathX.Lerp( 6f, 26f, k );
				f.Bulb.MaterialOverride = MathF.Sin( (float)f.SincePuff * flashRate ) > 0f ? Hot : (f.Gold ? GoldGlow : f.BulbLook);
				if ( k >= 1f ) { f.Bulb.MaterialOverride = f.Gold ? GoldGlow : f.BulbLook; f.Node.Scale = Vector3.One; Burst( f, null ); continue; }
				at = f.At.Value;   // it stops drifting while it swells
			}

			var lean = new Basis( Vector3.Right, MathF.Sin( b * 1.7f ) * 0.15f ) * new Basis( Vector3.Forward, MathF.Cos( b * 1.3f ) * 0.12f );
			f.Node.GlobalTransform = new Transform3D( new Basis( Vector3.Up, t * f.Spin + f.Phase ) * lean * Basis.FromScale( Vector3.One * scale ), at );
			f.At = at;
		}
	}
}

/// <summary> The shootable body of a glow bulb: one hit bursts it. </summary>
public partial class GlowBulb : StaticBody3D, IShootable
{
	internal AlienFloaters Owner2;
	internal AlienFloaters.Floater Floater;
	public Node ShotOwner => this;
	public bool IsDead => CollisionLayer == 0;
	public virtual void ReceiveShot( float damage, Node3D hitPart, Vector3 direction, Vector3 position, Vector3 origin, Node attacker, bool scoreHit )
	{
		if ( IsDead || Owner2 is null ) return;
		Owner2.Pop( this, attacker );
	}
}
