using Godot;

/// <summary>
/// The captain's keys on the wreck (issue #73, the Abyss's key hunt on the ship; user's pick 12/6). <see cref="Count"/>
/// keys lie through the ship's sections (the bridge, the smoking room, the crew's mess, a cabin, the engine room, the drained pool). Each one
/// found lights a lamp by the cargo hold's doors; with all of them the doors slide open, and after wave 20 the way on
/// to the Abyss zaps in inside the hold, in place of the teleporter out on the sand. The keys themselves are
/// <see cref="AbyssKeys"/>'s (taking, the mask online, the HUD); this lays them on the ship and runs the doors.
/// </summary>
public static class ShipKeys
{
	public const int Count = 6;

	/// <summary> Where the keys lie (ship space, on the floor) and the room each is in. </summary>
	public static readonly (string Room, Vector3 Local)[] Spots =
	{
		("bridge", new Vector3( 24.8f, ShipWreck.DeckMain + ShipWreck.Slab * 0.5f, 3f )),
		("crew mess", new Vector3( 42.6f, ShipWreck.FloorA + ShipWreck.Slab * 0.5f, 0f )),
		("cabin", new Vector3( -5.3f, ShipWreck.FloorB + ShipWreck.Slab * 0.5f, -4.2f )),
		("smoking room", new Vector3( 5.5f, ShipWreck.StoreyFloor( 2 ), -0.8f )),
		("swimming pool", new Vector3( 13f, ShipWreck.FloorHold + ShipWreck.Slab * 0.5f, 2f )),
		("engine room", new Vector3( -40.5f, ShipWreck.FloorHold + ShipWreck.Slab * 0.5f, 1.2f )),
	};

	/// <summary> The rooms whose keys are still out, for the HUD once three or fewer are left (playtest 12/10: two keys not
	/// found), e.g. " (left: the bridge, the smoking room)"; empty otherwise. Built again only when a key is taken. </summary>
	public static string LeftNote
	{
		get
		{
			if ( AbyssKeys.Mask == noteMask ) return note;
			noteMask = AbyssKeys.Mask;
			var left = Enumerable.Range( 0, Count ).Where( i => (noteMask & (1 << i)) == 0 ).Select( i => "the " + Spots[i].Room ).ToList();
			return note = left.Count is > 0 and <= 3 ? $" (left: {string.Join( ", ", left )})" : "";
		}
	}
	static int noteMask = -1;
	static string note = "";

	static float HoldFloor => ShipWreck.FloorHold + ShipWreck.Slab * 0.5f;
	/// <summary> The middle of the hold's floor (the way on goes here). </summary>
	public static Vector3 HoldCentre => ShipWreck.World( new Vector3( (ShipWreck.EngineEnd + ShipWreck.HoldEnd) * 0.5f, HoldFloor, 0f ) );
	/// <summary> The middle of the hold's doors (the keys' sparks fly here). </summary>
	public static Vector3 DoorCentre => ShipWreck.World( new Vector3( ShipWreck.EngineEnd - 0.3f, HoldFloor + DoorHigh * 0.5f, 0f ) );
	const float DoorHalf = 2.2f, DoorHigh = 2.6f;

	public static bool Open { get; private set; }
	static StaticBody3D doors;
	static readonly MeshInstance3D[] leaves = new MeshInstance3D[2];

	/// <summary> Whether a world point is in the hold (behind its doors). </summary>
	public static bool InHold( Vector3 world )
	{
		if ( !ShipWreck.Placed ) return false;
		var l = ShipWreck.Frame.AffineInverse() * world;
		return l.X > ShipWreck.EngineEnd && l.X < ShipWreck.HoldEnd && l.Y < ShipWreck.FloorB && MathF.Abs( l.Z ) < 8f;
	}

	/// <summary> The doors, shut, and a lamp per key on the bulkhead beside them (after the navmesh bake, like the loot rooms' doors). </summary>
	public static void BuildDoors( List<MeshInstance3D> lamps, Material lampOff, Color glow )
	{
		Open = false;
		if ( ShipWreck.Root is not { } root || !GodotObject.IsInstanceValid( root ) ) return;
		var steel = ShipTextures.Scanned( ShipTextures.Plates, new Color( 0.7f, 0.68f, 0.64f ), 1.2f, metal: 0.4f );
		var stripe = ShipTextures.Scanned( ShipTextures.Paint, new Color( 1f, 0.72f, 0.2f ), 0.6f );   // hazard paint, flaking
		doors = new StaticBody3D { Name = "Hold Doors", CollisionLayer = Layers.World, CollisionMask = 0 };
		root.AddChild( doors );
		var x = ShipWreck.EngineEnd - 0.2f;
		doors.AddChild( new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3( 0.2f, DoorHigh, DoorHalf * 2f ) }, Position = new Vector3( x, HoldFloor + DoorHigh * 0.5f, 0f ) } );
		for ( var i = 0; i < 2; i++ )
		{
			var s = i == 0 ? -1f : 1f;
			var leaf = new MeshInstance3D { Name = $"Leaf {i + 1}", Mesh = new BoxMesh { Size = new Vector3( 0.15f, DoorHigh, DoorHalf ) }, MaterialOverride = steel, Position = new Vector3( x, HoldFloor + DoorHigh * 0.5f, s * DoorHalf * 0.5f ) };
			doors.AddChild( leaf );
			// Hazard stripes and a wheel lock on each leaf.
			for ( var k = 0; k < 4; k++ )
				leaf.AddChild( new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3( 0.02f, 0.18f, DoorHalf * 0.9f ) }, MaterialOverride = stripe, Position = new Vector3( -0.085f, -DoorHigh * 0.5f + 0.25f + k * 0.35f, 0f ), Rotation = new Vector3( 0.5f, 0f, 0f ) } );
			leaf.AddChild( new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.3f, Rings = 16, RingSegments = 6 }, MaterialOverride = steel, Position = new Vector3( -0.1f, 0.2f, -s * DoorHalf * 0.3f ), Rotation = new Vector3( 0f, 0f, MathF.PI * 0.5f ) } );
			leaves[i] = leaf;
		}
		// The lamps: a row on the bulkhead to the high side of the doors.
		for ( var i = 0; i < Count; i++ )
		{
			var lamp = new MeshInstance3D { Name = $"Key Lamp {i + 1}", Mesh = new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 10, Rings = 5 }, MaterialOverride = lampOff, Position = new Vector3( x - 0.05f, HoldFloor + 2.8f, -(DoorHalf + 0.6f + i * 0.55f) ) };
			root.AddChild( lamp );
			lamp.AddChild( new OmniLight3D { Name = "Glow", LightColor = glow, LightEnergy = 0f, OmniRange = 3f, ShadowEnabled = false } );
			lamps.Add( lamp );
		}
	}

	/// <summary> Every key found: the doors grind apart into the bulkhead and stop blocking. </summary>
	public static void OpenDoors()
	{
		if ( Open || doors is null || !GodotObject.IsInstanceValid( doors ) ) return;
		Open = true;
		doors.CollisionLayer = 0;
		var at = DoorCentre;
		Sfx.Play( "boss_shove", at, 1f, 0.6f );
		Sfx.Play( "lamp_focus", at, 0.9f, 0.7f );
		var tween = doors.CreateTween().SetParallel();
		for ( var i = 0; i < 2; i++ )
		{
			if ( leaves[i] is not { } leaf || !GodotObject.IsInstanceValid( leaf ) ) continue;
			var s = i == 0 ? -1f : 1f;
			tween.TweenProperty( leaf, "position:z", s * DoorHalf * 1.5f, 3f ).SetTrans( Tween.TransitionType.Sine ).SetEase( Tween.EaseType.InOut );
		}
		foreach ( var p in PlayerSurvivor.All )
			if ( p.IsAlive && p.RealPosition.DistanceTo( at ) < 20f ) p.Juice?.Shake( 0.4f );
	}
}
