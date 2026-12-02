using Godot;

/// <summary>
/// Loot rooms in the wreck (user's ask: a reason to go inside): four of the deck B cabins (<see cref="Picks"/>) have a
/// shut door. A player who comes to it opens it (on every machine), and guards burst up inside (crabs and hermit crabs,
/// the host's, health by the wave, one more per extra player; not part of the round: <see cref="WaveDirector.SpawnGuard"/>).
/// The chest by the bed stays locked while any enemy is in the cabin. Then each player claims it once, on their own
/// machine for their own robot: a common room pays <see cref="CommonPoints"/>, fills every gun and heals; a rare room
/// (gold light under the door) pays <see cref="RarePoints"/> and holds a relic rolled for that player (<see cref="Relics"/>).
/// With room it is taken; with two held the HUD asks: tap use to pick which to give up, hold it to swap (the one given up
/// stays on the chest, so it can be swapped back). Built in ship space under <see cref="ShipWreck.Root"/>, after the
/// navmesh bake, so the cabins stay on it.
/// </summary>
public partial class LootRoom : Node3D
{
	public const int CommonPoints = 600, RarePoints = 300;
	public const float OpenRange = 3.6f, ClaimRange = 2.6f, GuardGrace = 2.5f, HoldToSwap = 0.7f;
	const float Room = 5f, Half = 1.3f, DoorHalf = 0.65f, DoorHigh = 2.4f;
	const float ChestScale = 0.6f;

	/// <summary> The cabins (ship space: the room's stern end along the ship, the side) and whether they are rare. </summary>
	public static readonly (float X, float Side, bool Rare)[] Picks =
	{
		(-29f, -1f, true),
		(-19f, 1f, false),
		(11f, -1f, false),
		(16f, 1f, true),
	};

	public static readonly List<LootRoom> All = new();
	/// <summary> The HUD prompt for the local robot (a chest in reach), or null. </summary>
	public static (string Title, string Text, Color Colour)? Prompt;
	/// <summary> Tests. </summary>
	public static int GuardsSpawned, Claims, Swaps;

	public bool Rare { get; private set; }
	public float X { get; private set; }
	public float Side { get; private set; }
	public bool DoorOpen { get; private set; }
	public bool Cleared { get; private set; }
	public bool Claimed { get; private set; }
	/// <summary> A rare chest's relic for the local robot (rolled on claim), or null once taken. </summary>
	public RelicId? Offer { get; private set; }
	public readonly List<Creature> Guards = new();
	/// <summary> Which held relic a swap would give up (tap use to change). </summary>
	public int SwapSlot { get; private set; }

	Node3D hinge, lid, item;
	StaticBody3D doorSolid;
	OmniLight3D glow;
	float openFor, lidFor = -1f, holdUse, itemSpin;
	double openedAt;

	static float Floor => ShipWreck.FloorB + ShipWreck.Slab * 0.5f;
	/// <summary> The door's foot (ship space). </summary>
	public Vector3 DoorLocal => new( X + Room * 0.5f, Floor, Side * Half );
	public Vector3 DoorWorld => ShipWreck.World( DoorLocal + new Vector3( 0f, 0.3f, 0f ) );
	public Vector3 ChestLocal => new( X + 3.4f, Floor, Side * 5.6f );
	public Vector3 ChestWorld => ShipWreck.World( ChestLocal );
	/// <summary> A point well inside the cabin (ship space). </summary>
	public Vector3 InsideLocal => new( X + 2f, Floor + 0.3f, Side * 4.4f );

	public static void Build( Node3D level )
	{
		Prompt = null;
		if ( ShipWreck.Root is not { } root || !GodotObject.IsInstanceValid( root ) ) return;
		foreach ( var (x, s, rare) in Picks )
		{
			var room = new LootRoom { Name = $"Loot Room {(rare ? "Rare" : "Common")} {x:0}{(s > 0 ? "+" : "-")}", X = x, Side = s, Rare = rare };
			root.AddChild( room );
			room.Make();
		}
		GD.Print( $"[loot] {All.Count} loot rooms, {All.Count( r => r.Rare )} rare" );
	}

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree()
	{
		All.Remove( this );
		if ( item is not null && IsInstanceValid( item ) ) item.QueueFree();
		if ( All.Count == 0 ) Prompt = null;
		// Leaving the wreck: guards still about go with it.
		foreach ( var g in Guards ) if ( IsInstanceValid( g ) && !g.IsDead && !Net.IsClient ) g.QueueFree();
	}

	static StandardMaterial3D wood, brass, plate;

	void Make()
	{
		wood ??= new StandardMaterial3D { AlbedoColor = new Color( 0.3f, 0.19f, 0.11f ), Roughness = 0.85f };
		brass ??= new StandardMaterial3D { AlbedoColor = new Color( 0.85f, 0.65f, 0.25f ), Metallic = 0.9f, Roughness = 0.35f };
		plate ??= new StandardMaterial3D { AlbedoColor = new Color( 1f, 0.8f, 0.3f ), EmissionEnabled = true, Emission = new Color( 1f, 0.7f, 0.2f ), EmissionEnergyMultiplier = 1.2f };
		// The door, hinged at the hallway wall's stern side of the doorway.
		hinge = new Node3D { Name = "Door Hinge", Position = DoorLocal - new Vector3( DoorHalf, 0f, 0f ) };
		AddChild( hinge );
		GunKit.Part( hinge, new BoxMesh { Size = new Vector3( DoorHalf * 2f - 0.04f, DoorHigh - 0.04f, 0.08f ) }, wood, new Vector3( DoorHalf, DoorHigh * 0.5f, 0f ), name: "Door" );
		foreach ( var y in new[] { 0.5f, 1.2f, 1.9f } )
			GunKit.Part( hinge, new BoxMesh { Size = new Vector3( DoorHalf * 2f - 0.2f, 0.05f, 0.1f ) }, Rare ? brass : wood, new Vector3( DoorHalf, y, 0f ), name: "Band" );
		GunKit.Part( hinge, new SphereMesh { Radius = 0.06f, Height = 0.12f }, brass, new Vector3( DoorHalf * 2f - 0.15f, 1.05f, -Side * 0.08f ), name: "Knob" );
		if ( Rare ) GunKit.Part( hinge, new BoxMesh { Size = new Vector3( 0.4f, 0.22f, 0.02f ) }, plate, new Vector3( DoorHalf, 1.6f, -Side * 0.06f ), name: "Plate" );
		doorSolid = new StaticBody3D { Name = "Door Solid", CollisionLayer = Layers.World, CollisionMask = 0 };
		doorSolid.AddChild( new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3( DoorHalf * 2f, DoorHigh, 0.12f ) }, Position = new Vector3( DoorHalf, DoorHigh * 0.5f, 0f ) } );
		hinge.AddChild( doorSolid );
		// The light inside, through the gap under the door: gold for a rare room.
		glow = new OmniLight3D
		{
			Name = "Room Glow", LightColor = Rare ? new Color( 1f, 0.75f, 0.3f ) : new Color( 0.6f, 0.85f, 1f ),
			LightEnergy = Rare ? 1.6f : 0.9f, OmniRange = 3.2f, ShadowEnabled = false, Position = new Vector3( X + 2.5f, Floor + 1f, Side * 4.5f ),
		};
		AddChild( glow );
		// The chest by the bed, facing the door.
		var chest = new Node3D { Name = "Loot Chest", Position = ChestLocal, Rotation = new Vector3( 0f, Side > 0f ? MathF.PI : 0f, 0f ), Scale = Vector3.One * ChestScale };
		AddChild( chest );
		lid = TreasureChest.Model( chest );
		lid.Rotation = new Vector3( -0.04f, 0f, 0f );
		if ( Rare ) GunKit.Part( chest, new BoxMesh { Size = new Vector3( 1.16f, 0.06f, 0.76f ) }, brass, new Vector3( 0f, 0.05f, 0f ), name: "Gold Foot" );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		if ( !DoorOpen ) { WatchDoor(); return; }
		// The door swings into the cabin.
		openFor += dt;
		var t = MathX.Clamp( openFor / 0.6f, 0f, 1f );
		hinge.Rotation = new Vector3( 0f, -Side * 1.75f * SmoothKit.Ease( t ), 0f );
		if ( !Cleared && Clock.Now - openedAt > GuardGrace && !EnemyInside() ) Clear();
		if ( lidFor >= 0f )
		{
			lidFor += dt;
			var u = MathX.Clamp( lidFor / 0.55f, 0f, 1f );
			lid.Rotation = new Vector3( -(SmoothKit.Ease( u ) * 1.95f + MathF.Sin( MathX.Clamp( (lidFor - 0.55f) / 0.4f, 0f, 1f ) * MathF.PI ) * 0.08f), 0f, 0f );
		}
		if ( item is not null && IsInstanceValid( item ) )
		{
			itemSpin += dt;
			item.GlobalPosition = ChestWorld + Up * (1.3f + 0.08f * MathF.Sin( itemSpin * 2.2f ));
			item.Rotation = new Vector3( 0f, itemSpin * 1.4f, 0f );
		}
		if ( Cleared ) Claim( dt );
	}

	/// <summary> World up as the cabin's floor sees it (the ship is heeled). </summary>
	static Vector3 Up => ShipWreck.Frame.Basis.Y.Normalized();

	void WatchDoor()
	{
		var at = DoorWorld;
		foreach ( var p in PlayerSurvivor.All )
			if ( p.IsAlive && p.RealPosition.DistanceTo( at ) < OpenRange ) { Open(); return; }
	}

	public void Open()
	{
		if ( DoorOpen ) return;
		DoorOpen = true;
		openedAt = Clock.Now;
		doorSolid.CollisionLayer = 0;
		Sfx.Play( "break_open", DoorWorld + Vector3.Up, 0.9f, 0.7f );
		Sfx.Play( "hull_groan", DoorWorld + Vector3.Up, 0.5f, 1.3f );
		if ( !Net.IsClient ) SpawnGuards();
		GD.Print( $"[loot] {Name}: the door opens, {Guards.Count} guards" );
	}

	/// <summary> How many guards burst up: 2 (3 in a rare room), one more for each player past the first. </summary>
	public int GuardCount => (Rare ? 3 : 2) + Math.Max( 0, PlayerSurvivor.All.Count - 1 );

	void SpawnGuards()
	{
		if ( WaveDirector.Current is not { } d ) return;
		var door = DoorWorld;
		for ( var i = 0; i < GuardCount; i++ )
		{
			var local = new Vector3( X + 1.2f + (i % 3) * 1.3f, Floor + 0.3f, Side * (3.8f + (i / 3) * 1.4f + (i % 2) * 0.6f) );
			var at = Nav.Closest( this, ShipWreck.World( local ) );
			if ( at == Vector3.Zero ) at = ShipWreck.World( local );
			var kind = Rare && i % 2 == 0 ? WaveDirector.EnemyKind.HermitCrab : WaveDirector.EnemyKind.Crab;
			if ( d.SpawnGuard( kind, at, door ) is Creature c ) { Guards.Add( c ); GuardsSpawned++; }
		}
	}

	/// <summary> Any living enemy in the cabin (ship space box), the host's or a puppet. </summary>
	public bool EnemyInside()
	{
		var inv = ShipWreck.Frame.AffineInverse();
		foreach ( var c in Creature.Everyone )
		{
			if ( !IsInstanceValid( c ) || c.IsDead || !c.IsEnemy ) continue;
			if ( Inside( inv * c.GlobalPosition ) ) return true;
		}
		return false;
	}

	public bool Inside( Vector3 local ) =>
		local.X > X - 0.1f && local.X < X + Room + 0.1f && local.Z * Side > Half - 0.2f && local.Z * Side < 8f && local.Y > ShipWreck.FloorB - 1f && local.Y < ShipWreck.FloorA + 0.5f;

	void Clear()
	{
		Cleared = true;
		glow.LightEnergy *= 1.6f;
		Sfx.Play( "buy", ChestWorld + Vector3.Up, 0.8f, 1.2f );
		GD.Print( $"[loot] {Name}: cleared" );
	}

	// ---- Claims: the local robot's, on its own machine ----

	void Claim( float dt )
	{
		var me = PlayerSurvivor.Local;
		if ( me is null || !me.IsAlive ) return;
		var near = me.RealPosition.DistanceTo( ChestWorld ) < ClaimRange;
		if ( !Claimed )
		{
			if ( near ) Take( me );
			return;
		}
		if ( Offer is not { } offer || !near ) { if ( Prompt is { } p && near ) Prompt = null; holdUse = 0f; return; }
		// A relic on the chest and two held: tap use to pick which to give up, hold it to swap.
		var def = Relics.Of( offer );
		if ( !Relics.Full ) { Pick( offer, -1 ); return; }
		SwapSlot = Math.Clamp( SwapSlot, 0, Relics.Held.Count - 1 );
		var c = me.Controller;
		if ( c.In.Pressed( "use" ) ) holdUse += dt;
		else
		{
			if ( holdUse > 0f && holdUse < HoldToSwap ) SwapSlot = (SwapSlot + 1) % Relics.Held.Count;
			holdUse = 0f;
		}
		if ( holdUse >= HoldToSwap ) { holdUse = -999f; SwapTo( SwapSlot ); return; }
		var give = Relics.Of( Relics.Held[SwapSlot] ).Name;
		Prompt = ($"{def.Name}: {def.Text}", $"Swap out {give}?  Tap to change, hold to swap", def.Colour);
	}

	void Take( PlayerSurvivor me )
	{
		Claimed = true;
		Claims++;
		lidFor = 0f;
		var at = ChestWorld + Up * 0.5f;
		Sfx.Play( "buy", at, 1f, 0.8f );
		Sfx.Play( "bubble_burst", at, 0.6f, 1.3f );
		TreasureChest.Coins( this, at );
		if ( !Rare )
		{
			me.RewardPoints( CommonPoints );
			foreach ( var w in me.Controller.GetChildren().OfType<PlayerWeapon>() ) w.RefillAmmo();
			me.Health.Heal( me.Health.MaxHealth );
			Toast( "Loot", $"+{CommonPoints} points, full ammo and health", new Color( 0.6f, 0.9f, 1f ) );
			GD.Print( $"[loot] {Name}: claimed, {CommonPoints} points, ammo and health" );
			return;
		}
		me.RewardPoints( RarePoints );
		var pool = Relics.Pool();
		if ( pool.Count == 0 ) { Toast( "Loot", $"+{RarePoints} points", new Color( 1f, 0.8f, 0.3f ) ); return; }
		SetOffer( pool[Rng.Int( 0, pool.Count - 1 )] );
		GD.Print( $"[loot] {Name}: claimed, a relic: {Relics.Of( Offer.Value ).Name}" );
	}

	/// <summary> Takes the relic on the chest (`slot` -1: into a free slot). </summary>
	void Pick( RelicId id, int slot )
	{
		var def = Relics.Of( id );
		if ( slot < 0 ) { if ( !Relics.Take( id ) ) return; SetOffer( null ); }
		else { SetOffer( Relics.Swap( slot, id ) ); Swaps++; }
		Sfx.Play2D( "buy", 0.9f, 1.4f );
		Toast( def.Name, def.Text, def.Colour );
	}

	/// <summary> Swaps the relic on the chest for the held one in `slot` (tests and the hold). </summary>
	public void SwapTo( int slot )
	{
		if ( Offer is not { } offer || slot < 0 || slot >= Relics.Held.Count ) return;
		Pick( offer, slot );
	}

	/// <summary> Tests: puts a relic on this (claimed) chest. </summary>
	public void TestOffer( RelicId id ) => SetOffer( id );

	void SetOffer( RelicId? id )
	{
		Offer = id;
		if ( item is not null && IsInstanceValid( item ) ) item.QueueFree();
		item = null;
		if ( id is not { } r || GetTree()?.CurrentScene is not Node3D scene ) return;
		item = new Node3D { Name = "Relic On Chest" };
		scene.AddChild( item );
		RelicLook.Build( item, r ).Scale = Vector3.One * 1.6f;
		item.GlobalPosition = ChestWorld + Up * 1.3f;
	}

	static double toastUntil;
	static (string Title, string Text, Color Colour) toast;

	static void Toast( string title, string text, Color colour )
	{
		toast = (title, text, colour);
		toastUntil = Clock.Real + 4.0;
	}

	/// <summary> What the HUD shows this frame: a chest's swap question, or what was just found. </summary>
	public static (string Title, string Text, Color Colour)? HudPrompt()
	{
		if ( All.Count == 0 ) return null;
		if ( Prompt is { } p && All.Any( r => r.Offer is not null && PlayerSurvivor.Local is { } me && me.RealPosition.DistanceTo( r.ChestWorld ) < ClaimRange ) ) return p;
		return Clock.Real < toastUntil ? toast : null;
	}
}
