using Godot;

/// <summary>
/// What every creature shares: its Health node, dying (once), the Killed event, the list of everything alive, and the
/// spawn and setup steps. Each creature builds its own body and brain on top.
/// A new creature: derive from this (or <see cref="PartCreature"/> if it is built from limbs that can be shot off),
/// write a static Spawn that calls <see cref="Place{T}"/>, and override Setup, OnDied and ReceiveShot.
/// </summary>
public abstract partial class Creature : Node3D, ICreature
{
	/// <summary> Every creature in the scene, of any kind (allies included). </summary>
	public static readonly List<Creature> Everyone = new();

	public bool IsDead => health?.IsDead ?? false;
	public Health Health => health ?? GetNodeOrNull<Health>( "Health" );   // the Health Spawn added, before Setup has run
	/// <summary> Setup has run (it is deferred a frame after the spawn): hits before that have no death hooked up. </summary>
	public bool IsSetUp => health is not null;
	/// <summary> Allies are left alone by the things that hunt creatures (the jetpack ram, the ally spider). </summary>
	public virtual bool IsEnemy => true;
	/// <summary> What it comes apart into (the chunking pass: <see cref="GibRecipes"/>); null keeps the old round blobs. </summary>
	public virtual GibRecipe Gibs => null;

	// Fear: the last one of a wave panics for a moment (WaveDirector.LastOnePanics). While scared, Seen gives the point
	// it runs to instead of the player. (Running when badly hurt was tried and dropped, user's choice.)
	Vector3 fleeTo;
	public double ScaredUntil;
	public bool Scared => Clock.Now < ScaredUntil;
	public static int Scares;
	/// <summary> Its cry when it spots a player and its call while it hunts (EnemyVoices); null for none. </summary>
	public virtual string Voice => null;
	public virtual float VoicePitch => 1f;
	public virtual float VoiceVolume => 1f;
	/// <summary> How much longer than usual it waits between calls (EnemyVoices). </summary>
	public virtual float CallSpacing => 1f;
	/// <summary> Bosses, kamikazes, scenery and swarms don't run. </summary>
	public virtual bool CanScare => IsEnemy;

	/// <summary> Runs from the nearest player for a while (a point well away, inside the map). </summary>
	public void Scare( float seconds )
	{
		if ( Puppet || IsDead || !CanScare ) return;
		var p = PlayerSurvivor.FindNearestAlive( GlobalPosition );
		if ( p is null ) return;
		var away = (GlobalPosition - p.WorldPosition).Flat().SafeNormal();
		if ( away == Vector3.Zero ) away = Rng.OnSphere().Flat().SafeNormal();
		away = (away + Rng.OnSphere().Flat() * 0.4f).SafeNormal();
		fleeTo = Sculpt.InBounds( GlobalPosition + away * 14f ) with { Y = p.WorldPosition.Y };
		ScaredUntil = Clock.Now + seconds;
		Scares++;
		OnScared( seconds );
	}

	/// <summary> Creatures with their own way of fleeing (the crabs' panic) take it here. </summary>
	protected virtual void OnScared( float seconds ) { }

	/// <summary> Where it sees this player: the player, or while scared the point it is running to. </summary>
	protected Vector3 Seen( PlayerSurvivor p ) => Scared ? fleeTo : p.WorldPosition;
	/// <summary> Where to head for to reach this player: round its flank while further off (<see cref="Flank"/>), the player
	/// close up; either way moved off its neighbours (<see cref="Crowd"/>).
	/// In the ship it is always the player (playtest 12/10: mobs lost in the ship): a flank point or crowd offset there
	/// lands behind a bulkhead, in the next cabin or on the deck above, and the walker went off to that room instead. </summary>
	public Vector3 Approach( PlayerSurvivor p ) => Scared ? fleeTo : InShip( p ) ? p.WorldPosition : Flank.Point( this, p ) + Crowd.Offset( this );
	bool InShip( PlayerSurvivor p ) => ShipWreck.Placed && (AreaTwo.ShipLevel || ShipWreck.Inside( p.WorldPosition ) || ShipWreck.Inside( GlobalPosition ));
	/// <summary> Walks the navmesh itself (its agent finds the way round walls; the Abyss's route map is for the rest). </summary>
	public bool PathsOnNav => this is JunkCrab or SeaSpider or PistolShrimp or MantisShrimp or DrownedCrew;
	/// <summary>
	/// In the Abyss a chaser far round the maze from its player hunts faster, up to <see cref="HuntBoostMax"/> times its speed
	/// from 60 m of route on (user's ask: players out after the keys should feel hunted, not left alone).
	/// </summary>
	public float HuntBoost( PlayerSurvivor p )
	{
		if ( p is null || !ChaseMap.Active ) return 1f;
		var route = MathF.Min( ChaseMap.RouteLength( GlobalPosition, p.WorldPosition ), 200f );
		return 1f + (HuntBoostMax - 1f) * Mathf.SmoothStep( 25f, 60f, route );
	}
	public const float HuntBoostMax = 1.45f;
	/// <summary> The colour of its goo (the haze a big one leaves when it dies). </summary>
	public virtual Color Blood => new( 0.35f, 0.8f, 0.3f );
	/// <summary>
	/// How much of a blast or shock (pickups, straight to health) gets through: 1 for most, less for armoured ones.
	/// </summary>
	public virtual float AreaDamageScale => 1f;
	/// <summary> A weak spot (Headhunter's bonus; every other part counts as a limb for Limb Ripper). Most creatures' first part is the head. </summary>
	public virtual bool WeakSpot( int index ) => index == 0;
	/// <summary> How hard it is to drag (the Gore Vac's pull): its full health stands in for its weight. </summary>
	public virtual float Weight => health?.MaxHealth ?? 100f;
	/// <summary> Can the Gore Vac drag it at all (bosses are far too heavy). </summary>
	public virtual bool Pullable => Weight < 1000f;
	/// <summary> Dragged by the Gore Vac (or blown away): moved this far (m) on top of its own movement. </summary>
	public virtual void Pull( Vector3 delta ) { if ( !Puppet ) GlobalPosition += delta; }   // a puppet goes where the host's copy goes
	/// <summary> Caught in a Bubble Cannon bubble (BubbleTrap): it stops thinking while the bubble carries it. </summary>
	public bool Bubbled;
	/// <summary> Swam through alien goo (<see cref="Mutation"/>): bigger, glowing, tougher and faster. </summary>
	public bool Mutated;
	/// <summary> On Hook-Bot's Grab Reel (held or flung): its brain is off and it is moved freely, like a bubbled one. </summary>
	public bool Grabbed;
	/// <summary> Carried by something (a bubble or the Grab Reel): moved directly, not snapped back to the navmesh. </summary>
	public bool Carried => Bubbled || Grabbed;
	/// <summary> Its brain is off: the dev menu froze enemies, it is in a bubble or grabbed, or it is an online copy of the host's (Puppet). </summary>
	/// <summary> Its brain is off this frame (`Frozen`), for systems outside the creature (BossShove). </summary>
	public bool BrainOff => Frozen;
	protected bool Frozen => Puppet || DevFlags.FreezeEnemies || Bubbled || Grabbed || Clock.Now < StunnedUntil || (DaveyJones.InLocker && this is not DaveyJones);
	/// <summary> Stunned until then (a harpoon yank, a lure's jaw): its brain is off for a moment. Bosses ignore it. </summary>
	public double StunnedUntil;
	/// <summary> Stuns it for a while (never shortens one; bosses, too heavy to pull, shrug it off). </summary>
	public void Stun( float seconds ) { if ( Pullable ) StunnedUntil = Math.Max( StunnedUntil, Clock.Now + seconds ); }
	public event Action<Creature> Killed;
	/// <summary> Any creature died (Chef's Kiss listens). </summary>
	public static event Action<Creature> AnyKilled;
	/// <summary> A cleaner wrasse's shield round it (soaks hits first; see NetCreatures.Intercept). </summary>
	public CleanerWard Ward;

	// ---- Online (NetCreatures) ----
	/// <summary> Its number online (0 offline, or not shared). </summary>
	public int NetId;
	/// <summary> A joiner's copy of the host's creature: no brain here, placed from the host's snapshots. </summary>
	public bool Puppet;
	Vector3 puppetPosition, puppetVelocity;
	Quaternion puppetRotation = Quaternion.Identity;
	double puppetStateAt = -1;

	/// <summary> A snapshot from the host: where it is and its facing. </summary>
	public void SetPuppetTarget( Vector3 position, Quaternion rotation )
	{
		var now = Clock.Real;
		if ( puppetStateAt > 0 && now - puppetStateAt > 0.01 ) puppetVelocity = puppetVelocity.Lerp( (position - puppetPosition) / (float)(now - puppetStateAt), 0.5f );
		if ( puppetStateAt < 0 || position.DistanceTo( GlobalPosition ) > 6f ) GlobalPosition = position;
		puppetPosition = position;
		puppetRotation = rotation;
		puppetStateAt = now;
	}

	/// <summary> Every frame on a joiner: eased toward the host's spot, a little ahead along its speed. </summary>
	public void StepPuppet( float dt )
	{
		if ( puppetStateAt < 0 ) return;
		var ahead = (float)Math.Min( 0.12, Clock.Real - puppetStateAt );
		GlobalPosition = GlobalPosition.Lerp( puppetPosition + puppetVelocity * ahead, 1f - MathF.Exp( -14f * dt ) );
		var q = GlobalBasis.Orthonormalized().GetRotationQuaternion().SafeSlerp( puppetRotation, 1f - MathF.Exp( -12f * dt ) );
		GlobalBasis = new Basis( q ) * Basis.FromScale( GlobalBasis.Scale );
		PuppetMoved( puppetVelocity );
	}

	/// <summary>
	/// Online, the host: what a joiner's copy needs to draw its attacks (its move, how far into it, where it aims),
	/// added to each snapshot. Most creatures send nothing.
	/// </summary>
	public virtual void NetWrite( List<float> state ) { }
	/// <summary> Online, a joiner's copy: the host's attack state from <see cref="NetWrite"/>. </summary>
	public virtual void NetRead( ReadOnlySpan<float> state ) { }
	/// <summary> A timer from the host: taken when the move changed or it drifted (so it runs smoothly between snapshots). </summary>
	protected static void NetTimer( ref TimeSince timer, float host, bool changed )
	{
		if ( changed || MathF.Abs( (float)timer - host ) > 0.2f ) timer = host;
	}

	/// <summary> A puppet's speed, for the ones that animate from their own walking (the crab and spider legs). </summary>
	protected virtual void PuppetMoved( Vector3 velocity ) { }

	/// <summary> The host's health for this creature: a joiner's copy follows it, and dies when it does. </summary>
	public void SetNetHealth( float current )
	{
		if ( health is null || health.IsDead || current < 0f ) return;   // -1: the host's copy isn't set up yet
		if ( current <= 0f ) { health.Kill(); return; }
		health.Current = MathF.Min( health.MaxHealth, current );
	}

	protected Health health;
	protected GoreSystem gore;
	protected bool diedLocally;
	protected TimeSince timeSinceDeath;
	protected Vector3 lastShotDirection = Vector3.Forward;
	/// <summary> Has burst into gore (<see cref="MobBurst"/>). </summary>
	public bool Gored { get; private set; }
	/// <summary> Its death is its own full gory burst (the first mobs, the bosses): the shared one is skipped. </summary>
	public virtual bool OwnGore => false;
	/// <summary> Where the shared burst goes off, and how big it is (1 is about a crab). </summary>
	protected virtual Vector3 BurstCentre => GlobalPosition + Vector3.Up * 0.6f;
	protected virtual float BurstSize => 1f;
	/// <summary> How far up off the floor it comes to rest when thrown down (m): 0 for walkers, more for swimmers. </summary>
	public virtual float LandLift => 0f;

	/// <summary>
	/// A swimmer with no floor under it (slammed into the sand, or under the map): put back on top of the floor above it,
	/// `lift` up. Called when its own short floor ray missed (or started inside). It is under the floor when the nearest
	/// floor above it (4 m first, then 40) has open water over it but nothing facing down between it and the mob, so one
	/// high up in a cave (a roof's underside overhead) is never put on the roof.
	/// </summary>
	protected Vector3 OutOfFloor( Vector3 position, float lift )
	{
		foreach ( var up in Probe )
		{
			var top = Trace.Ray( this, position + Vector3.Up * up, position, Layers.World );
			if ( !top.Hit || top.StartedSolid ) continue;
			if ( top.Normal.Y < 0.3f ) return position;
			// A roof over open water: something facing down below that floor (not the floor's own underside, which the
			// sea floor also has).
			var under = Trace.Ray( this, position, top.HitPosition + Vector3.Up * 0.1f, Layers.World );
			if ( under.Hit && !under.StartedSolid && under.Normal.Y < -0.1f && under.HitPosition.DistanceTo( top.HitPosition ) > 0.2f ) return position;
			Unstuck++;
			return top.HitPosition + Vector3.Up * lift;
		}
		return position;
	}
	static readonly float[] Probe = { 4f, 40f };
	/// <summary> Tests: swimmers put back on top of the floor. </summary>
	public static int Unstuck;

	/// <summary> The shared gory death burst (<see cref="MobBurst"/>) here, with its own gibs and goo. </summary>
	protected void GoreBurst( Vector3 at, float size, Color? goo = null )
	{
		if ( Gored ) return;
		Gored = true;
		MobBurst.Explode( at, lastShotDirection, Gibs, goo ?? Blood, size, lastShotPointBlank );
	}
	protected bool lastShotPointBlank;

	/// <summary> Puts a new creature in the scene with its Health (the shared half of every Spawn). </summary>
	protected static T Place<T>( T creature, Node parent, Vector3 position, float maxHealth ) where T : Creature
	{
		parent.AddChild( creature );
		creature.GlobalPosition = position;
		var h = new Health();
		h.ResetTo( maxHealth );
		creature.AddChild( h );
		return creature;
	}

	public override void _Ready()
	{
		Everyone.Add( this );
		NetCreatures.Born( this );
		Track( true );
		// Deferred: Spawn adds the Health and sets hue, size and so on after the node enters the tree.
		CallDeferred( MethodName.RunSetup );
	}

	public override void _ExitTree()
	{
		Everyone.Remove( this );
		NetCreatures.Gone( this );
		Track( false );
		Cleanup();
	}

	/// <summary> Creatures set up since the last frame (for the hitch line). </summary>
	public static int SpawnedThisFrame;

	void RunSetup()
	{
		SpawnedThisFrame++;
		using var _ = Perf.Time( "setup " + GetType().Name );
		Setup();
		MobPace.Apply( this );   // after Setup: some set their speeds there
		// Its pieces are built while it swims in (a frame at a time), not all at once on the frame it dies.
		if ( Gibs is { } recipe ) GibKit.Prewarm( recipe );
	}

	/// <summary> Adds this to (or removes it from) its own kind's list. </summary>
	protected abstract void Track( bool add );

	/// <summary> Builds the creature. Call <see cref="BeginSetup"/> first. </summary>
	protected abstract void Setup();

	/// <summary> Leaving the scene: free anything that lives outside this node (a top-level rig, beams). </summary>
	protected virtual void Cleanup() { }

	/// <summary> Health ran out. Raise Killed and fall apart. </summary>
	protected abstract void OnDied();

	public abstract void ReceiveShot( int index, float damage, Vector3 direction, Vector3 position, Vector3 origin, PlayerSurvivor shooter, bool scoreHit );

	/// <summary> Finds the Health that Spawn added (or makes one), the gore system, and listens for death. </summary>
	protected void BeginSetup( float defaultHealth )
	{
		health = GetNodeOrNull<Health>( "Health" );
		if ( health is null ) { health = new Health(); health.ResetTo( defaultHealth ); AddChild( health ); }
		gore = GoreSystem.Get();
		health.Died += () =>
		{
			timeSinceDeath = 0f;
			// Each death throws a lot of pieces (about 10 ms); a dozen in one blast used to make one 250 ms frame. Past
			// DeathBudgetMs a frame, the falling apart waits for the next frame (Killed still goes now, for the wave).
			var frame = Engine.GetProcessFrames();
			if ( frame != deathFrame ) { deathFrame = frame; deathMs = 0; }
			if ( deathMs >= DeathBudgetMs ) { RaiseKilled(); lateDeaths.Enqueue( this ); return; }
			FallApart();
		};
	}

	/// <summary> How much of a frame deaths may take before the rest wait for the next (ms). </summary>
	public const double DeathBudgetMs = 6.0;
	static ulong deathFrame;
	static double deathMs;
	static readonly Queue<Creature> lateDeaths = new();

	void FallApart()
	{
		var t0 = Time.GetTicksUsec();
		using ( Perf.Time( "on died" ) ) OnDied();
		// Every mob bursts into gore (user's ask): one whose death didn't, and that has no full burst of its own, gets the shared one.
		if ( !Gored && !OwnGore ) GoreBurst( BurstCentre, BurstSize );
		deathMs += (Time.GetTicksUsec() - t0) / 1000.0;
	}

	/// <summary> Deaths that waited for a quieter frame (called each frame by Clock). </summary>
	public static void RunLateDeaths()
	{
		if ( lateDeaths.Count == 0 ) return;
		var frame = Engine.GetProcessFrames();
		if ( frame != deathFrame ) { deathFrame = frame; deathMs = 0; }
		while ( lateDeaths.Count > 0 && deathMs < DeathBudgetMs )
		{
			var c = lateDeaths.Dequeue();
			if ( IsInstanceValid( c ) && c.IsInsideTree() ) c.FallApart();
		}
	}

	/// <summary> Would this much damage (after the part's multiplier) kill it? A killing shot skips the hit's wound. </summary>
	protected bool Lethal( float dealt ) => health is not null && !health.Invulnerable && !DevFlags.OneShot && dealt >= health.Current;

	bool killedRaised;
	protected void RaiseKilled() { if ( killedRaised ) return; killedRaised = true; SeaStir.Died( this ); Killed?.Invoke( this ); AnyKilled?.Invoke( this ); }

	/// <summary> Remembers where the last shot came from (the death uses it to throw the pieces). </summary>
	protected void NoteShot( Vector3 direction, Vector3 position, Vector3 origin )
	{
		lastShotDirection = direction;
		lastShotPointBlank = (position - origin).Length() < CreatureGore.OverkillRange * U.In;
	}

	/// <summary> Turns to face a direction on the ground, at a rate (per second). </summary>
	protected void Face( Vector3 direction, float rate, float dt )
	{
		var flat = direction.Flat();
		if ( flat.IsNearlyZero() ) return;
		var wanted = Shapes.LookAt( flat ).GetRotationQuaternion();
		GlobalBasis = new Basis( GlobalBasis.Orthonormalized().GetRotationQuaternion().SafeSlerp( wanted, MathX.Clamp( dt * rate, 0f, 1f ) ) );
	}

	/// <summary> The angle of an eyelid's edge for how much of the eye it covers (0 open, 1 shut). </summary>
	protected static float LidEdge( float coverage ) => MathX.Deg( MathF.Asin( 1f - 2f * MathX.Clamp( coverage, 0f, 1f ) ) );
}

/// <summary>
/// A creature built from a tree of parts (the crab, the spider, the boss): each part is its own shootable body with
/// its own health, hangs off a parent part, and can be shot off along with everything below it.
/// </summary>
public abstract partial class PartCreature : Creature
{
	protected sealed class Part
	{
		public int Index;
		public int Parent = -1;
		public CreaturePart Go;
		public float Health;
		public float MaxHealth;
		public bool Gone;
		public float Hurt;
		public TimeSince Flash = 99f;
		public readonly List<(MeshInstance3D Renderer, Color Tint)> Renderers = new();
		/// <summary> The colour last given to each renderer (same order): unchanged, it isn't sent again. </summary>
		public readonly List<Color> Applied = new();
		public Vector3 LastPosition;
		public Vector3 Velocity;
		public Basis Rest = Basis.Identity;
	}

	/// <summary>
	/// How much the parts poke into each other (model trials): for each pair of parts that are not root/parent/child,
	/// the share of one part's mesh points inside the other's meshes (their own boxes, shrunk 10% so touching is
	/// fine). Returns the worst pair and its share, 0..1.
	/// </summary>
	public (float Share, string Pair) ClipReport()
	{
		var boxes = new List<(Part Part, Transform3D ToLocal, Aabb Box)>();
		var points = new Dictionary<Part, List<Vector3>>();
		foreach ( var p in parts )
		{
			if ( p is null || p.Gone ) continue;
			var list = points[p] = new List<Vector3>();
			foreach ( var (r, _) in p.Renderers )
			{
				if ( !IsInstanceValid( r ) || r.Mesh is null ) continue;
				var box = r.Mesh.GetAabb();
				boxes.Add( (p, r.GlobalTransform.AffineInverse(), box.Grow( -0.1f * box.Size.Length() / 3f )) );
				for ( var s = 0; s < r.Mesh.GetSurfaceCount(); s++ )
				{
					var verts = r.Mesh.SurfaceGetArrays( s )[(int)Mesh.ArrayType.Vertex].AsVector3Array();
					var step = Math.Max( 1, verts.Length / 200 );
					for ( var i = 0; i < verts.Length; i += step ) list.Add( r.GlobalTransform * verts[i] );
				}
			}
		}
		var worst = (0f, "");
		foreach ( var (a, pts) in points )
			foreach ( var b in points.Keys )
			{
				if ( a == b || a.Parent < 0 || b.Parent < 0 || a.Parent == b.Index || b.Parent == a.Index || pts.Count == 0 ) continue;
				var inside = pts.Count( q => boxes.Any( x => x.Part == b && x.Box.HasPoint( x.ToLocal * q ) ) );
				var share = inside / (float)pts.Count;
				if ( share > worst.Item1 ) worst = (share, $"{a.Go.Name} in {b.Go.Name}");
			}
		return worst;
	}

	/// <summary> Bit per part index: set once that part has been shot off. </summary>
	public int GoneMask;

	/// <summary> Every part by index (a null slot is a part this creature was built without). </summary>
	protected Part[] parts;
	/// <summary> The top-level node the parts hang from. </summary>
	protected Node3D rig;

	/// <summary> Prefix for part and piece names ("Crab"). </summary>
	protected abstract string Kind { get; }
	/// <summary> Collision layer of the parts (allies can't be shot: 0). </summary>
	protected virtual uint PartLayer => Layers.Creature;
	/// <summary> The colour of what's inside. </summary>
	protected abstract Color GibGoo { get; }
	public override Color Blood => GibGoo;

	protected override void Cleanup()
	{
		if ( rig is not null && IsInstanceValid( rig ) ) rig.QueueFree();
	}

	protected bool Has( int index ) => parts[index] is { Gone: false };

	/// <summary> Its limbs still on (every part but the root): which, the part node, health left and full health. </summary>
	public List<(int Index, CreaturePart Go, float Health, float MaxHealth)> Limbs()
	{
		var list = new List<(int, CreaturePart, float, float)>();
		if ( parts is null ) return list;
		foreach ( var p in parts )
			if ( p is { Gone: false } && p.Parent >= 0 && p.MaxHealth > 0f && IsInstanceValid( p.Go ) ) list.Add( (p.Index, p.Go, p.Health, p.MaxHealth) );
		return list;
	}

	protected Part AddPart( int index, int parent, Node3D parentGo, string name, Vector3 sboxPosition, Basis rotation, float hp )
	{
		var go = new CreaturePart { Name = $"{Kind} {name}", Creature = this, Index = index, CollisionLayer = PartLayer, CollisionMask = 0 };
		parentGo.AddChild( go );
		go.Transform = new Transform3D( rotation, U.Sbox( sboxPosition ) );
		var part = new Part { Index = index, Parent = parent, Go = go, Health = hp, MaxHealth = hp };
		parts[index] = part;
		return part;
	}

	/// <summary> A hit capsule on a part, between two points in the part's s&box space (inches). </summary>
	protected void Trigger( Part part, Vector3 from, Vector3 to, float radius )
	{
		var a = U.Sbox( from );
		var b = U.Sbox( to );
		var axis = b - a;
		var length = axis.Length();
		var shape = new CapsuleShape3D { Radius = radius * U.In, Height = length + radius * 2f * U.In };
		var basis = length > 1e-5f ? new Basis( new Quaternion( Vector3.Up, axis / length ) ) : Basis.Identity;
		part.Go.AddChild( new CollisionShape3D { Shape = shape, Transform = new Transform3D( basis, (a + b) * 0.5f ) } );
	}

	/// <summary> The bits for a part and everything hanging below it. </summary>
	protected int SubtreeMask( int index )
	{
		var mask = 1 << index;
		for ( var i = 0; i < parts.Length; i++ )
		{
			if ( i == index || parts[i] is null ) continue;
			for ( var p = parts[i].Parent; p >= 0; p = parts[p].Parent )
				if ( p == index ) { mask |= 1 << i; break; }
		}
		return mask;
	}

	protected void MarkGone( int index )
	{
		var mask = SubtreeMask( index );
		for ( var i = 0; i < parts.Length; i++ )
			if ( (mask & (1 << i)) != 0 && parts[i] is not null ) parts[i].Gone = true;
	}

	/// <summary> Can the parts be tinted yet (the boss waits until it has finished appearing). </summary>
	protected virtual bool TintReady => true;
	/// <summary> After a renderer got its tint this frame (the boss re-lights its eye here). </summary>
	protected virtual void Tinted( Part part, MeshInstance3D renderer, Color tint ) { }

	/// <summary> Every frame: darkens hurt parts, flashes ones just hit, and tracks how fast each part is moving. </summary>
	/// <summary> Re-tint every frame even when nothing changed (MC-51's eye glow writes over its tint). </summary>
	protected virtual bool AlwaysTint => false;

	protected void TintParts( float dt )
	{
		var ready = TintReady;
		var always = AlwaysTint;
		foreach ( var part in parts )
		{
			if ( part is null || part.Gone ) continue;
			var flash = MathX.Clamp( 1f - part.Flash / 0.1f, 0f, 1f );
			var renderers = part.Renderers;
			while ( part.Applied.Count < renderers.Count ) part.Applied.Add( new Color( -1f, -1f, -1f, -1f ) );
			for ( var i = 0; i < renderers.Count && ready; i++ )
			{
				var (renderer, tint) = renderers[i];
				if ( !IsInstanceValid( renderer ) ) continue;
				var color = (tint.Lerp( tint * 0.5f, part.Hurt ) with { A = 1f }).Lerp( Colors.White * 3f, flash );
				// A material change is costly (every renderer of every enemy, every frame): only when the colour moved.
				if ( always || !color.IsEqualApprox( part.Applied[i] ) )
				{
					Shapes.Tint( renderer, color );
					part.Applied[i] = color;
					if ( renderer.GetChildCount() > 0 ) Handmade.FlashPieces( renderer, flash );   // a hand-built model's pieces on it
				}
				Tinted( part, renderer, tint );
			}
			var position = part.Go.GlobalPosition;
			part.Velocity = (position - part.LastPosition) / MathF.Max( dt, 0.0001f );
			part.LastPosition = position;
		}
	}

	/// <summary>
	/// A part (and what hangs off it) comes loose as a physics piece, its hit capsules made solid. Push in s&box
	/// units/s; the gib's radius is in inches.
	/// </summary>
	protected Node3D Detach( Part part, Vector3 push, float spin, float gibRadius, float gibHealth, float gibMass, bool squareUp = true )
	{
		using var perf = Perf.Time( "detach" );
		var source = part.Go;
		var piece = new Node3D { Name = $"{Kind} Piece" };
		GetTree().CurrentScene.AddChild( piece );
		piece.GlobalTransform = squareUp ? source.GlobalTransform.Orthonormalized() : source.GlobalTransform;
		var shapes = new List<(Shape3D Shape, Transform3D Global)>();
		foreach ( var shape in source.FindChildren( "*", "CollisionShape3D", true, false ).OfType<CollisionShape3D>() )
			shapes.Add( (shape.Shape, shape.GlobalTransform) );
		foreach ( var child in source.GetChildren().OfType<Node3D>().ToList() )
			if ( child is not CollisionShape3D ) child.Reparent( piece, true );
		// Sub-parts (a shin under a thigh) are bodies themselves: strip their bodies, keep their meshes.
		foreach ( var sub in piece.FindChildren( "*", "StaticBody3D", true, false ).OfType<CreaturePart>().ToList() )
		{
			var holder = new Node3D { Name = sub.Name };
			sub.GetParent().AddChild( holder );
			holder.GlobalTransform = sub.GlobalTransform;
			foreach ( var c in sub.GetChildren().OfType<Node3D>().ToList() ) if ( c is not CollisionShape3D ) c.Reparent( holder, true );
			sub.QueueFree();
		}
		source.QueueFree();
		var gib = Gib.Attach( piece, gore, gibRadius, gibHealth, gibMass, part.Velocity * 0.4f + push * U.In, GibGoo, addCollider: shapes.Count == 0 );
		foreach ( var (shape, global) in shapes )
		{
			var cs = new CollisionShape3D { Shape = shape };
			gib.AddChild( cs );
			cs.GlobalTransform = global.Orthonormalized();
		}
		gib.AngularVelocity = Rng.InSphere( spin );
		return piece;
	}
}
