using Godot;

/// <summary>
/// Enemies online (<see cref="Net"/>). The host runs every creature: its brain, its moves and every hit on it. Each
/// creature gets a number there; joiners build a copy of it (a puppet: its brain off, <see cref="Creature.Puppet"/>)
/// from a spawn message, place it from the host's snapshots, and replay the host's hits on it, so limbs come off and it
/// dies and bursts the same way. A joiner's own shots never hurt a puppet directly: the hit that counts is the one its
/// robot lands on the host (where its presses drive the same gun).
/// </summary>
public static class NetCreatures
{
	static int nextId = 1;
	static readonly Dictionary<int, Creature> byId = new();
	/// <summary> A joiner replaying the host's hit: the puppet takes it. </summary>
	public static bool Applying;
	/// <summary> Host: the creature whose ReceiveShot was just sent (its Health hit inside it isn't sent again). </summary>
	static Creature inShot;
	static ulong inShotFrame;

	public const float SnapshotRate = 15f;
	/// <summary> Tests: hits the host sent that another player's robot landed. </summary>
	public static int RemoteShots;
	const int SnapshotHead = 12;   // id, x, y, z, qx, qy, qz, qw, health, shield, mutated, then how many attack state floats follow
	static readonly List<float> extra = new();

	public static Creature Find( int id ) => byId.TryGetValue( id, out var c ) && GodotObject.IsInstanceValid( c ) ? c : null;

	/// <summary> A level reload: the numbers start again (the creatures are gone). </summary>
	public static void Reset()
	{
		byId.Clear();
		nextId = 1;
	}

	// ---- Born and gone ----

	/// <summary> Creature._Ready. The host numbers it and (once its spawner has set its look) tells the joiners. </summary>
	public static void Born( Creature c )
	{
		if ( !Net.IsHost ) return;
		c.NetId = nextId++;
		byId[c.NetId] = c;
		Net.Instance?.CallDeferred( Net.MethodName.AnnounceCreature, c );
	}

	/// <summary> Creature._ExitTree. </summary>
	public static void Gone( Creature c )
	{
		if ( c.NetId == 0 ) return;
		byId.Remove( c.NetId );
		if ( Net.IsHost && !c.IsDead ) Net.Instance?.SendCreatureGone( c.NetId );   // despawned, not killed
		else if ( Net.IsHost ) Net.Instance?.SendCreatureDied( c.NetId );   // killed (it may have gone the same frame)
	}

	/// <summary> What a joiner needs to build a copy: kind, place, facing, health, and its look. </summary>
	public static (string Kind, float[] Look) Describe( Creature c ) => c switch
	{
		HermitCrab x => ("HermitCrab", new[] { x.Hue, x.Size, (float)x.Shell }),
		JunkCrab x => ("JunkCrab", new[] { x.Hue, x.Size }),
		PufferBomber => ("PufferBomber", Array.Empty<float>()),
		BagJelly => ("BagJelly", Array.Empty<float>()),
		PistolShrimp => ("PistolShrimp", Array.Empty<float>()),
		DrownedCrew x => ("DrownedCrew", new[] { (float)x.Kind, x.Seed }),
		MantisShrimp => ("MantisShrimp", Array.Empty<float>()),
		Charioteer => ("Charioteer", Array.Empty<float>()),
		PhilosopherSquid => ("PhilosopherSquid", Array.Empty<float>()),
		OlympianTurtle => ("OlympianTurtle", Array.Empty<float>()),
		CleanerWrasse => ("CleanerWrasse", Array.Empty<float>()),
		MimicOctopus x => ("MimicOctopus", new[] { (float)x.Look, x.DisguiseHeight }),
		Bloober x => ("Bloober", new[] { x.Hue, x.Small ? 1f : 0f }),
		Squilien x => ("Squilien", new[] { x.Hue, 0f }),
		RockyShark x => ("RockyShark", new[] { x.Hue, x.Size }),
		// The owner's peer id in two 16 bit halves (a float rounds ids past 2^24).
		SeaSpider x => ("SeaSpider", new[] { x.Hue, x.GrownSize > 0f ? x.GrownSize : x.Size, x.IsAlly ? 1f : 0f, ((x.OwnerPlayer?.NetPeer ?? 0) >> 16) & 0xFFFF, (x.OwnerPlayer?.NetPeer ?? 0) & 0xFFFF, x.HatchAge }),
		Mermaid x => ("Mermaid", new[] { x.Male ? 1f : 0f, x.Archer ? 1f : 0f, x.HairColour }),
		Seahorse => ("Seahorse", Array.Empty<float>()),
		Angler => ("Angler", Array.Empty<float>()),
		CaveWarden => ("CaveWarden", Array.Empty<float>()),
		Leviathan => ("Leviathan", Array.Empty<float>()),
		LanternMother => ("LanternMother", Array.Empty<float>()),
		KingRaymond => ("KingRaymond", Array.Empty<float>()),
		GardenEel x => ("GardenEel", new[] { (float)x.Tint }),
		Stingray => ("Stingray", Array.Empty<float>()),
		MC61 => ("MC61", Array.Empty<float>()),
		Kraken x => ("Kraken", new[] { x.HelmetHealth }),
		Poseidon => ("Poseidon", Array.Empty<float>()),
		MermaidQueen => ("MermaidQueen", Array.Empty<float>()),
		LighthouseHermit => ("LighthouseHermit", Array.Empty<float>()),
		DeepDiver => ("DeepDiver", Array.Empty<float>()),
		DaveyJones => ("DaveyJones", Array.Empty<float>()),
		HomingMissile => ("HomingMissile", Array.Empty<float>()),
		FishSwarm x => ("FishSwarm", new[] { x.Colour.R, x.Colour.G, x.Colour.B, x.Count, (float)x.Theme, x.Seed }),
		_ => (c.GetType().Name, Array.Empty<float>()),
	};

	/// <summary> A joiner builds the host's creature as a puppet. </summary>
	public static void Build( int id, string kind, Vector3 position, Quaternion rotation, float maxHealth, float health, float[] look )
	{
		if ( Find( id ) is not null || (Engine.GetMainLoop() as SceneTree)?.CurrentScene is not Node3D scene ) return;
		float L( int i, float fallback = 0f ) => look is not null && i < look.Length ? look[i] : fallback;
		Creature c = kind switch
		{
			"HermitCrab" => Set( HermitCrab.Spawn( scene, position, maxHealth ), x => { x.Hue = L( 0, -1f ); x.Size = L( 1, 1f ); x.Shell = (HermitCrab.ShellKind)(int)L( 2 ); } ),
			"PufferBomber" => PufferBomber.Spawn( scene, position, maxHealth ),
			"BagJelly" => BagJelly.Spawn( scene, position, maxHealth ),
			"PistolShrimp" => PistolShrimp.Spawn( scene, position, maxHealth ),
			"DrownedCrew" => DrownedCrew.Spawn( scene, position, maxHealth, (DrownedCrew.Rank)(int)L( 0 ), (int)L( 1 ) ),
			"MantisShrimp" => MantisShrimp.Spawn( scene, position, maxHealth ),
			"Charioteer" => Charioteer.Spawn( scene, position, maxHealth ),
			"PhilosopherSquid" => PhilosopherSquid.Spawn( scene, position, maxHealth ),
			"OlympianTurtle" => OlympianTurtle.Spawn( scene, position, maxHealth ),
			"CleanerWrasse" => CleanerWrasse.Spawn( scene, position, maxHealth ),
			"MimicOctopus" => Set( MimicOctopus.Spawn( scene, position, maxHealth ), x => { x.Look = (MimicOctopus.Disguise)(int)L( 0 ); x.DisguiseHeight = L( 1, 1.8f ); } ),
			"JunkCrab" => Set( JunkCrab.Spawn( scene, position, maxHealth ), x => { x.Hue = L( 0, -1f ); x.Size = L( 1, 1f ); } ),
			"Bloober" => Set( Bloober.Spawn( scene, position, maxHealth ), x => { x.Hue = L( 0, -1f ); x.Small = L( 1 ) > 0.5f; } ),
			"SixPack" => SixPack.Spawn( scene, position, maxHealth, withEels: false ),
			"Squilien" => Set( Squilien.Spawn( scene, position, maxHealth ), x => x.Hue = L( 0, -1f ) ),
			"RockyShark" => Set( RockyShark.Spawn( scene, position, maxHealth ), x => { x.Hue = L( 0, -1f ); x.Size = L( 1, 1f ); } ),
			"SeaSpider" => Set( SeaSpider.Spawn( scene, position, maxHealth, L( 2 ) > 0.5f, PlayerOf( ((long)L( 3 ) << 16) | (long)L( 4 ) ) ), x => { x.Hue = L( 0, -1f ); x.Size = L( 1, 1f ); if ( L( 5, -1f ) >= 0f ) x.StartHatch( L( 5, -1f ) ); } ),
			"MermaidQueen" => MermaidQueen.Spawn( scene, position, maxHealth ),
			"LighthouseHermit" => LighthouseHermit.Spawn( scene, position, maxHealth ),
			"DeepDiver" => DeepDiver.Spawn( scene, position, maxHealth ),
			"Mermaid" => Set( Mermaid.Spawn( scene, position, maxHealth, L( 0 ) > 0.5f, L( 1 ) > 0.5f ), x => x.HairColour = (int)L( 2 ) ),
			"Seahorse" => Seahorse.Spawn( scene, position, maxHealth ),
			"Angler" => Angler.Spawn( scene, position, maxHealth ),
			"CaveWarden" => CaveWarden.Spawn( scene, position, maxHealth ),
			"Leviathan" => Leviathan.Spawn( scene, position, maxHealth ),
			"LanternMother" => LanternMother.Spawn( scene, position, maxHealth ),
			"Stingray" => Stingray.Spawn( scene, position, maxHealth ),
			"KingRaymond" => KingRaymond.Spawn( scene, position, maxHealth ),
			"GardenEel" => Set( GardenEel.Spawn( scene, position, maxHealth ), x => x.Tint = (int)L( 0 ) ),
			"MC61" => MC61.Spawn( scene, position, maxHealth ),
			"Kraken" => Set( Kraken.Spawn( scene, position, maxHealth ), x => x.HelmetHealth = L( 0, 1200f ) ),
			"Poseidon" => Poseidon.Spawn( scene, position, maxHealth ),
			"DaveyJones" => DaveyJones.Spawn( scene, position, maxHealth ),
			"HomingMissile" => HomingMissile.Launch( scene, position, Vector3.Forward, null ),
			// The host's max health, not Count x FishHealth: a wave swarm has less, and the joiner's copy thinned out on its first hit.
			"FishSwarm" => Set( FishSwarm.Spawn( scene, position, new Color( L( 0, 1f ), L( 1, 0.8f ), L( 2, 0.2f ) ), (int)L( 3, 14f ), 0f, 0f, 0f, Math.Max( 1, (int)L( 5, 1f ) ), (FishLooks.Kind)(int)L( 4, 0f ) ), x => x.Health?.ResetTo( maxHealth ) ),
			_ => null,
		};
		if ( c is null ) { GD.PushWarning( $"[net] can't build a {kind} here yet" ); return; }
		c.NetId = id;
		c.Puppet = true;
		c.GlobalBasis = new Basis( rotation );
		c.SetPuppetTarget( position, rotation );
		byId[id] = c;
		if ( health < maxHealth ) c.CallDeferred( Creature.MethodName.SetNetHealth, health );
	}

	static T Set<T>( T c, Action<T> look ) where T : Creature { look( c ); return c; }

	/// <summary> The robot of a peer on this machine (the local one, or a remote one). </summary>
	public static PlayerController PlayerOf( long peer )
	{
		if ( peer == 0 ) return null;
		if ( peer == Net.Me ) return PlayerSurvivor.Local?.Controller;
		return Net.RemoteOf( peer );
	}

	/// <summary>
	/// A peer id in a snapshot: ids run up to 2^31 and a float holds whole numbers only to 2^24, so it goes as two
	/// 16 bit halves (sent as one float, a joiner never matched its own id).
	/// </summary>
	public static void WritePeer( List<float> s, long peer ) { s.Add( (peer >> 16) & 0xFFFF ); s.Add( peer & 0xFFFF ); }
	public static long ReadPeer( ReadOnlySpan<float> s, int at ) => ((long)s[at] << 16) | (long)s[at + 1];

	// ---- Hits ----

	/// <summary>
	/// The first line of every creature's ReceiveShot. Host: tells the joiners about the hit, then takes it. Joiner:
	/// a puppet only takes hits the host sent (true means: skip it).
	/// </summary>
	public static bool Intercept( Creature c, int index, ref float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit )
	{
		if ( !Applying && !requested )
		{
			Relics.OnHit( c, ref damage, shooter, true );   // the local robot's relics, before it lands or is sent
			if ( c.Mutated ) damage *= Mutation.Armour;   // a mutant shrugs off part of it (once, where the shot started)
		}
		if ( !Net.Online ) return Shielded( c, ref damage, position );
		if ( Net.IsHost )
		{
			if ( c.NetId == 0 ) return Shielded( c, ref damage, position );
			// Another player's shots count as their own machine saw them land (sent as requests): the copy of their
			// robot here, aiming from a few frames ago, would miss what they hit.
			if ( shooter?.Controller is { IsRemote: true } && !requested ) return true;
			if ( Shielded( c, ref damage, position ) ) return true;   // the shield took it all: nothing to send
			inShot = c;
			inShotFrame = Engine.GetProcessFrames();
			var peer = shooter?.Controller?.NetPeer ?? 0;
			if ( peer > 1 ) RemoteShots++;
			Net.Instance?.SendShot( c.NetId, index, damage, direction, position, origin, peer, scoreHit );
			return false;
		}
		if ( !c.Puppet ) return Shielded( c, ref damage, position );
		if ( Applying ) return false;
		// This player's own shot on the host's creature: the host takes it (and sends it back to everyone).
		if ( shooter?.Controller is { IsRemote: false } && c.NetId > 0 ) Net.Instance?.SendShotRequest( c.NetId, index, damage, direction, position, origin, scoreHit );
		return true;
	}

	/// <summary>
	/// Health.OnDamage on a creature (blasts, shocks, bleeding: anything that skips ReceiveShot). Host: sends it unless
	/// it is the inside of a shot already sent. Joiner: a puppet only takes what the host sent (true: skip it).
	/// </summary>
	public static bool InterceptHealth( Creature c, ref DamageInfo damage )
	{
		if ( !Applying && !requested ) Relics.OnHit( c, ref damage.Damage, damage.Attacker, false );
		if ( !Net.Online ) return Shielded( c, ref damage.Damage, damage.Position );
		if ( Net.IsHost )
		{
			if ( c.NetId == 0 ) return Shielded( c, ref damage.Damage, damage.Position );
			if ( inShot == c && inShotFrame == Engine.GetProcessFrames() ) { inShot = null; return false; }
			if ( ControllerOf( damage.Attacker ) is { IsRemote: true } && !requested ) return true;   // its owner sends it
			if ( Shielded( c, ref damage.Damage, damage.Position ) ) return true;
			var peer = damage.Attacker is PlayerSurvivor s ? s.Controller?.NetPeer ?? 0 : damage.Attacker is PlayerController pc ? pc.NetPeer : 0;
			Net.Instance?.SendHealthHit( c.NetId, damage.Damage, damage.Position, damage.Origin, peer );
			return false;
		}
		if ( !c.Puppet ) return Shielded( c, ref damage.Damage, damage.Position );
		if ( Applying ) return false;
		if ( ControllerOf( damage.Attacker ) is { IsRemote: false } && c.NetId > 0 ) Net.Instance?.SendHealthRequest( c.NetId, damage.Damage, damage.Position, damage.Origin );
		return true;
	}

	/// <summary>
	/// A cleaner wrasse's shield takes the hit first, where the creature is run (the host, or offline); a joiner's copy
	/// only shows the host's shield. True: it took all of it.
	/// </summary>
	static bool Shielded( Creature c, ref float damage, Vector3 at )
	{
		if ( c.Puppet || c.Ward is not { } w || !GodotObject.IsInstanceValid( w ) ) return false;
		damage = w.Soak( damage, at );
		return damage <= 0f;
	}

	static PlayerController ControllerOf( Node attacker ) => attacker switch
	{
		PlayerSurvivor s when GodotObject.IsInstanceValid( s ) => s.Controller,
		PlayerController pc when GodotObject.IsInstanceValid( pc ) => pc,
		_ => null,
	};

	/// <summary> The host is applying a joiner's own hit. </summary>
	static bool requested;

	/// <summary>
	/// `using var _ = NetCreatures.OwnerRuns( owner );` round what the host's copy of another player's robot does to an
	/// enemy that only the host moves (one reeled in on Hook-Bot's line, a human pinball): the joiner can't run that on
	/// its puppet, so the host's blows from it count.
	/// </summary>
	public static OwnerScope OwnerRuns( PlayerController owner )
	{
		if ( !Net.IsHost || owner is not { IsRemote: true } || requested ) return default;
		requested = true;
		return new OwnerScope( true );
	}

	public readonly struct OwnerScope : IDisposable
	{
		readonly bool set;
		public OwnerScope( bool set ) => this.set = set;
		public void Dispose() { if ( set ) requested = false; }
	}

	/// <summary> The host: a joiner's shot landed on its copy of this creature; it counts here as if fired here. </summary>
	public static void ApplyShotRequest( long peer, int id, int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, bool scoreHit )
	{
		if ( Find( id ) is not { IsDead: false } c ) return;
		var shooter = Net.RemoteOf( peer )?.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" );
		requested = true;
		try { c.ReceiveShot( index, damage, direction, position, origin, shooter, scoreHit ); }
		finally { requested = false; }
	}

	public static void ApplyHealthRequest( long peer, int id, float damage, Vector3 position, Vector3 origin )
	{
		if ( Find( id ) is not { IsDead: false } c || c.Health is not { } h ) return;
		requested = true;
		try { h.OnDamage( new DamageInfo { Damage = damage, Position = position, Origin = origin, Attacker = Net.RemoteOf( peer )?.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) } ); }
		finally { requested = false; }
	}

	/// <summary> A joiner replays the host's shot on its puppet. </summary>
	public static void ApplyShot( int id, int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, long shooterPeer, bool scoreHit )
	{
		if ( Find( id ) is not { IsDead: false } c ) return;
		if ( Later( c, () => ApplyShot( id, index, damage, direction, position, origin, shooterPeer, scoreHit ) ) ) return;
		var shooter = PlayerOf( shooterPeer )?.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" );
		Applying = true;
		try { c.ReceiveShot( index, damage, direction, position, origin, shooter, scoreHit ); }
		finally { Applying = false; }
	}

	public static void ApplyHealthHit( int id, float damage, Vector3 position, Vector3 origin, long attackerPeer )
	{
		if ( Find( id ) is not { IsDead: false } c || c.Health is not { } h ) return;
		if ( Later( c, () => ApplyHealthHit( id, damage, position, origin, attackerPeer ) ) ) return;
		Applying = true;
		try { h.OnDamage( new DamageInfo { Damage = damage, Position = position, Origin = origin, Attacker = PlayerOf( attackerPeer )?.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" ) } ); }
		finally { Applying = false; }
	}

	/// <summary>
	/// A hit for a copy built this very frame (its Setup is deferred): it waits until after Setup. A missile shot down as it
	/// was launched crashed here (no health yet).
	/// </summary>
	static bool Later( Creature c, Action apply )
	{
		if ( c.IsSetUp ) return false;
		// Once: still not set up after that, the hit is dropped (the snapshots carry its health anyway).
		Callable.From( () => { if ( GodotObject.IsInstanceValid( c ) && c.IsSetUp ) apply(); } ).CallDeferred();
		return true;
	}

	// ---- Snapshots ----

	static readonly List<float> snapList = new();

	/// <summary> Host: where every numbered creature is, its facing and health. </summary>
	public static float[] Snapshot()
	{
		var list = snapList;   // reused (30 a second, with every creature)
		list.Clear();
		foreach ( var (id, c) in byId )
		{
			if ( !GodotObject.IsInstanceValid( c ) || !c.IsInsideTree() ) continue;
			var p = c.GlobalPosition;
			var q = c.GlobalBasis.Orthonormalized().GetRotationQuaternion();
			list.Add( id ); list.Add( p.X ); list.Add( p.Y ); list.Add( p.Z );
			list.Add( q.X ); list.Add( q.Y ); list.Add( q.Z ); list.Add( q.W );
			list.Add( c.Health is { } h ? (h.IsDead ? 0f : MathF.Max( 0.01f, h.Current )) : -1f );
			list.Add( c.Ward is { } w && GodotObject.IsInstanceValid( w ) ? w.Fraction : 0f );
			list.Add( c.Mutated ? 1f : 0f );
			extra.Clear();
			if ( !c.IsDead ) c.NetWrite( extra );
			list.Add( extra.Count );
			list.AddRange( extra );
		}
		return list.ToArray();
	}

	/// <summary> A joiner: the host's snapshot sets each puppet's goal (and health, and death). </summary>
	public static void ApplySnapshot( float[] data )
	{
		if ( data is null ) return;
		for ( var i = 0; i + SnapshotHead <= data.Length; )
		{
			var count = (int)data[i + 11];
			var next = i + SnapshotHead + count;
			if ( next > data.Length ) return;
			if ( Find( (int)data[i] ) is { } c && c.Puppet )
			{
				c.SetPuppetTarget( new Vector3( data[i + 1], data[i + 2], data[i + 3] ), new Quaternion( data[i + 4], data[i + 5], data[i + 6], data[i + 7] ).Normalized() );
				c.SetNetHealth( data[i + 8] );
				if ( !c.IsDead ) CleanerWard.FromHost( c, data[i + 9] );
				if ( !c.IsDead && !c.Mutated && data[i + 10] > 0.5f ) Mutation.Apply( c );
				if ( count > 0 && !c.IsDead ) c.NetRead( new ReadOnlySpan<float>( data, i + SnapshotHead, count ) );
			}
			i = next;
		}
	}

	/// <summary> A joiner, every frame before the creatures run: eases each puppet toward the host's spot. </summary>
	public static void StepPuppets( float dt )
	{
		foreach ( var c in byId.Values )
			if ( GodotObject.IsInstanceValid( c ) && c.Puppet && !c.IsDead ) c.StepPuppet( dt );
	}
}
