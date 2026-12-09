using Godot;

/// <summary>
/// The far side of the teleporter (issue #35): the same sea floor, now with a solid flat plain holding the sunken
/// liner (<see cref="ShipWreck"/>). Going there rebuilds the ground in place: everything set on the sea floor keeps its
/// height above the ground, the plants and props that stood where the plain is are cleared away, the ship is built,
/// the navmesh is baked again, and the player arrives on a pad at the edge of the basin, looking at the wreck.
/// Wave 11 then begins. Metres.
/// </summary>
public static class AreaTwo
{
	/// <summary> Where the player arrives: the basin's edge on the wreck's side, facing it. </summary>
	public static readonly Vector3 ArrivalFlat = new( 0f, 0f, -36f );
	/// <summary> Near where the next teleporter (to Atlantis, after wave 20) zaps in: the old basin, past the stations. </summary>
	public static readonly Vector3 TeleporterNear = new( 0f, 0f, -14f );

	public static bool Active => SeaTerrain.Area == 2;

	/// <summary>
	/// Issue #77: the ship's insides are the whole second stage. The way there is a breach in a stretch of the liner's
	/// hull showing through the shore's rim (in place of the teleporter); you come out inside it, the sand fallen in
	/// behind you, and every wave from 11 to 20 is fought indoors. False: the old wreck site, ship and sand both.
	/// </summary>
	public static bool ShipLevel = true;

	/// <summary>
	/// Where the hull with the breach shows on the shore (issue #77): on the wreck's side (-Z, where the wreck site
	/// puts it), out across the basin to just short of where the hills start to climb. The breach's mouth, on the ground.
	/// </summary>
	public static Vector3 ShoreBreachSpot( Node3D level )
	{
		var floor = SeaTerrain.HeightAt( new Vector3( 0f, 0f, -55f ) );
		var z = -55f;
		while ( z > -SeaTerrain.BaseHalfSize + 12f && SeaTerrain.HeightAt( new Vector3( 0f, 0f, z - 1f ) ) - floor < 2f ) z -= 1f;
		var at = new Vector3( 0f, 0f, z + 4f );
		at.Y = SeaTerrain.HeightAt( at );
		var on = Nav.Closest( level, at );
		return on == Vector3.Zero || on.DistanceTo( at ) > 3f ? at : on;
	}

	public static void Go( Node3D level, PlayerController controller )
	{
		if ( Active || level is null ) return;
		var watch = System.Diagnostics.Stopwatch.StartNew();
		AlienSaucer.Clear();   // the shore's crashed saucer (#75) stays behind
		// What stands on the sea floor, and how high above the ground (measured on the old ground).
		var settled = new List<(Node3D Node, float Lift)>();
		foreach ( var n in level.FindChildren( "*", "Node3D", true, false ).OfType<Node3D>() )
		{
			var parent = n.GetParent();
			if ( parent is null ) continue;
			var kind = Level.Kind( parent );
			// A prop's collider (VegetationColliders) is its own body beside it: it follows its prop below, not on its own
			// (moved on its own it stretched less than its cliff and stayed behind as an invisible wall, playtest).
			if ( n is StaticBody3D && n.HasMeta( "kind" ) && (string)n.GetMeta( "kind" ) == "Solid" ) continue;
			if ( kind is "Dressing" or "Zombie Spawns" || parent.Name.ToString() == "Sea Dressing" )
				settled.Add( (n, n.GlobalPosition.Y - SeaTerrain.HeightAt( n.GlobalPosition )) );
		}

		SeaTerrain.Area = 2;
		DiveCrater.ClearAll( level.GetTree() );   // the craters belong to the old ground
		ShipWreck.Place();
		var cleared = 0;
		foreach ( var (n, lift) in settled )
		{
			if ( !GodotObject.IsInstanceValid( n ) ) continue;
			var p = n.GlobalPosition;
			// The wreck site is wider (the 1.8x liner): the rim cliffs go out to the new rim, grown to close the gaps, and the
			// sea life past the basin spreads out over the new hills. Spawn points stay.
			if ( !n.IsInGroup( "spawn_point" ) )
			{
				var cliff = Level.Kind( n ).StartsWith( "Cliff" );
				var stretch = Spread( p, cliff );
				p = new Vector3( p.X * stretch, p.Y, p.Z * stretch );
				if ( cliff ) n.Scale *= RimStretch;
				n.GlobalPosition = p;
			}
			if ( OnPlain( p, 3f ) )
			{
				if ( n.IsInGroup( "spawn_point" ) )
				{
					// Spawn points step off the plain, toward the basin.
					var off = new Vector3( p.X, 0f, SeaTerrain.PlainCentre.Y + SeaTerrain.PlainHalf.Y + 6f );
					n.GlobalPosition = off with { Y = SeaTerrain.HeightAt( off ) };
					continue;
				}
				if ( SolidOf( n ) is { } gone ) { gone.GetParent().RemoveChild( gone ); gone.Free(); }
				n.GetParent().RemoveChild( n );
				n.Free();
				cleared++;
				continue;
			}
			n.GlobalPosition = p with { Y = SeaTerrain.HeightAt( p ) + lift };
			// Its collider goes with it. A grown rim cliff keeps its collider's old size: growing it too (remade or scaled)
			// broke the wreck site's navmesh, and the rim is the map's edge anyway.
			if ( SolidOf( n ) is { } solid ) solid.GlobalPosition = n.GlobalPosition;
		}
		if ( level.GetNodeOrNull<AlienFloaters>( "Alien Floaters" ) is { } floaters )
			floaters.Resettle( p => OnPlain( p, 2f ) );

		SeaTerrain.Build( level );
		ShipWreck.Build( level );
		// No glow bulbs inside the ship: they burst when walked up to, and the rooms are too tight to step back.
		Caustics.AddTo( level );
		// Deeper than the shore: half way to the Abyss's darkness (user's ask).
		AbyssMood.Darken( level, AbyssMood.WreckDepth );
		if ( !ShipLevel ) PlaceStations( level, new Dictionary<BuyStationKind, Vector3>
		{
			[BuyStationKind.Ammo] = new( -6f, 0f, -27f ),
			[BuyStationKind.Health] = new( -2.2f, 0f, -25f ),
			[BuyStationKind.Damage] = new( 2.2f, 0f, -25f ),
		}, ArrivalFlat, p => SeaTerrain.HeightAt( p ) );
		DumpingSigns.Place( level );
		JunkPile.Lay( level );   // this area's junk piles (none past the wreck site), before the navmesh
		Nav.Bake( level );
		LootRoom.Build( level );   // after the bake: a shut door would cut its cabin off the navmesh
		AbyssKeys.PlaceShip( level );   // the captain's keys and the hold's doors (issue #73), after the bake too
		AlienBarrel.Lay( level );   // before the mines: they keep off the barrels
		SeaMine.Lay( level );
		EelBed.Lay( level );

		if ( ShipLevel )
		{
			// The drowned crew's looks, sculpted now behind the load rather than as each one rises in a fight.
			var crewWatch = System.Diagnostics.Stopwatch.StartNew();
			while ( DrownedCrew.PrepareNext() ) { }
			GD.Print( $"[area2] crew looks ready in {crewWatch.ElapsedMilliseconds} ms" );
			// Inside, just in from the breach (the sand fell in behind), looking into the ship. No pad: the way in was the breach.
			if ( controller is not null )
			{
				var inside = Nav.Closest( controller, ShipWreck.World( ShipWreck.ArriveLocal ) );
				controller.GlobalPosition = (inside == Vector3.Zero ? ShipWreck.World( ShipWreck.ArriveLocal ) : inside) + Vector3.Up * 0.1f;
				controller.Velocity = Vector3.Zero;
				var look = (ShipWreck.Turn * new Vector3( -1f, 0f, -0.6f )).Flat().Normalized();
				controller.EyeAngles = new Angles( 0f, MathX.Deg( MathF.Atan2( -look.X, -look.Z ) ), 0f );
			}
			ShipOcclusion.Add( level );   // the shore behind the hull and past the murk is not drawn (fps in the ship, 12/7)
			WaveDirector.Current?.TeleportDone();
			GD.Print( $"[area2] inside the wreck in {watch.ElapsedMilliseconds} ms, {cleared} props cleared off the plain" );
			return;
		}
		// The arrival pad, and the player on it looking at the wreck.
		var arrive = ArrivalFlat with { Y = SeaTerrain.HeightAt( ArrivalFlat ) };
		var pad = new Teleporter { Name = "Arrival Pad", Arrival = true };
		level.AddChild( pad );
		pad.GlobalPosition = arrive;
		if ( controller is not null )
		{
			var land = Nav.Closest( controller, arrive + new Vector3( 0f, 0f, 2.5f ) );
			controller.GlobalPosition = (land == Vector3.Zero ? arrive : land) + Vector3.Up * 0.1f;
			controller.Velocity = Vector3.Zero;
			var toShip = (ShipWreck.Frame.Origin - controller.GlobalPosition).Flat().Normalized();
			controller.EyeAngles = new Angles( 0f, MathX.Deg( MathF.Atan2( -toShip.X, -toShip.Z ) ), 0f );
		}
		WaveDirector.Current?.TeleportDone();
		GD.Print( $"[area2] the wreck site in {watch.ElapsedMilliseconds} ms, {cleared} props cleared off the plain" );
	}

	static Node3D SolidOf( Node3D prop ) =>
		prop.HasMeta( VegetationColliders.SolidMeta ) && prop.GetMeta( VegetationColliders.SolidMeta ).AsGodotObject() is Node3D s && GodotObject.IsInstanceValid( s ) ? s : null;

	/// <summary> How far the rim moved out on the wider wreck site (the cliffs stood `HalfSize - 9` in). </summary>
	static float RimStretch => (SeaTerrain.WreckHalfSize - 9f) / (SeaTerrain.BaseHalfSize - 9f);

	/// <summary> How much a prop at `p` (the shore's layout) is pushed out: the basin stays, the hills stretch to the wider rim. </summary>
	static float Spread( Vector3 p, bool cliff )
	{
		if ( cliff ) return RimStretch;
		var edge = MathF.Max( MathF.Abs( p.X ), MathF.Abs( p.Z ) );
		var t = MathX.Clamp( (edge - 40f) / (SeaTerrain.BaseHalfSize - 9f - 40f), 0f, 1f );
		return 1f + (RimStretch - 1f) * t * t * (3f - 2f * t);
	}

	/// <summary> The trident shooter's price. </summary>
	public const int TridentCost = 1500;

	/// <summary>
	/// Moves the buy stations to a new area (playtest): the level's own three (with everything bought at them, so the
	/// upgrades and their prices carry on) stand at the given spots, set on the ground and facing `lookAt` (the arrival pad). Plants and props in the way are cleared.
	/// </summary>
	public static void PlaceStations( Node3D level, Dictionary<BuyStationKind, Vector3> spots, Vector3 lookAt, Func<Vector3, float> ground )
	{
		Vector3 Ground( Vector3 p ) => p with { Y = ground( p ) };
		Vector3 Facing( Vector3 p ) => (lookAt - p).Flat();

		var used = new List<Vector3>();
		foreach ( var body in level.GetTree().GetNodesInGroup( "buy_station" ).OfType<Node3D>().ToList() )
		{
			if ( body.GetNodeOrNull<BuyStation>( "BuyStation" ) is not { } station || !spots.TryGetValue( station.Kind, out var spot ) ) continue;
			if ( body.GetParent() is not Node3D node ) continue;
			var at = Ground( spot );
			node.GlobalTransform = new Transform3D( Shapes.LookAt( Facing( at ) ), at );
			used.Add( at );
		}
		var cleared = ClearAround( level, used );
		GD.Print( $"[area2] {used.Count} buy stations by the arrival pad, {cleared} props cleared round them" );
	}

	/// <summary> Clears what grows or lies within 2.8 m of each spot (plants, their solid shapes, rocks and the sea props). </summary>
	public static int ClearAround( Node3D level, List<Vector3> used, float radius = 2.8f )
	{
		var cleared = 0;
		foreach ( var n in level.FindChildren( "*", "Node3D", true, false ).OfType<Node3D>().ToList() )
		{
			if ( !GodotObject.IsInstanceValid( n ) || n.GetParent() is not { } parent ) continue;
			if ( !(Level.Kind( parent ) == "Dressing" || parent.Name.ToString() == "Sea Dressing") ) continue;
			if ( !used.Any( u => u.Flat().DistanceTo( n.GlobalPosition.Flat() ) < radius ) ) continue;
			parent.RemoveChild( n );
			n.Free();
			cleared++;
		}
		return cleared;
	}

	/// <summary> On the wreck site's plain (with a margin). </summary>
	public static bool OnPlain( Vector3 p, float margin ) =>
		MathF.Abs( p.X - SeaTerrain.PlainCentre.X ) < SeaTerrain.PlainHalf.X + margin && MathF.Abs( p.Z - SeaTerrain.PlainCentre.Y ) < SeaTerrain.PlainHalf.Y + margin;
}
