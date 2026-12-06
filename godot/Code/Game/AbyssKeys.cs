using Godot;

/// <summary>
/// The Abyss's keys (user's design: nothing drew the players out of the hub). <see cref="Count"/> golden keys float
/// over rock plinths out in the maze's middle and outer rings, spread round the cavern, each with a faint beam up to
/// the roof so it can be seen over the walls. Walking into one takes it: a flash, a bell, and a spark of gold flies to
/// the statue, where one of the lamps on its base lights. With every key taken and the wave-30 boss beaten, the
/// statue grinds aside and the hole under it is the way on to Atlantis (in place of the teleporter: <see cref="Teleporter"/>
/// in its hole form, <see cref="AbyssStatue.SlideAside"/>).
/// Online the host keeps which are taken (<see cref="Mask"/>, sent with the wave state); a joiner asks the host when
/// it walks into one. Spots come from a fixed seed, so every machine builds the same ones.
/// </summary>
public static class AbyssKeys
{
	/// <summary> Keys to find (5, then 8 after the 12/6 playtest: the Abyss was the most fun part, make it last; issue #68). </summary>
	public const int AbyssCount = 8;
	/// <summary> Keys to find here: the Abyss's, or the captain's on the wreck (issue #73, <see cref="ShipKeys"/>). </summary>
	public static int Count => OnShip ? ShipKeys.Count : AbyssCount;
	/// <summary> The keys laid last are the wreck's (<see cref="PlaceShip"/>), not the Abyss's. </summary>
	public static bool OnShip { get; private set; }
	/// <summary> An area with keys to hunt: the wreck site or the Abyss. </summary>
	public static bool InPlay => AbyssArea.Active || (AreaTwo.Active && ShipWreck.Placed);
	/// <summary> Where a taken key's spark flies: the statue, or the hold's doors. </summary>
	public static Vector3 Target => OnShip ? ShipKeys.DoorCentre : AbyssStatue.Root is { } s && GodotObject.IsInstanceValid( s ) ? s.GlobalPosition + Vector3.Up * 3f : Vector3.Zero;
	/// <summary> How close (m, across the floor) a player must come to take a key. </summary>
	public const float Reach = 1.8f;
	public static readonly Color Gold = new( 1f, 0.78f, 0.3f );
	/// <summary> Plain cave stone (the maze's own rock paint takes its colour from the mesh). </summary>
	public static readonly StandardMaterial3D Stone = new() { AlbedoColor = new Color( 0.3f, 0.29f, 0.31f ), Roughness = 0.95f };

	public static readonly List<Vector3> Spots = new();
	static readonly List<KeyPickup> keys = new();
	static readonly List<MeshInstance3D> lamps = new();
	static StandardMaterial3D lampOn, lampOff;
	/// <summary> Which keys are taken (bit per key). </summary>
	public static int Mask { get; private set; }
	public static int Found => System.Numerics.BitOperations.PopCount( (uint)Mask );
	public static bool AllFound => Found >= Count;

	/// <summary> Lays the keys and the statue's lamps (after the maze, the statue and the props; before the mines). </summary>
	public static void Place( Node3D root )
	{
		OnShip = false;
		Mask = 0;
		keys.Clear();
		lamps.Clear();
		Spots.Clear();
		var random = new Random( 5151 );
		// Corridor cells of the middle and outer rings, well off the walls, the props and the main tunnels (out in the side passages).
		var candidates = new List<(Vector3 At, int Ring)>();
		for ( var k = 1; k < 3; k++ )
			for ( var s = 0; s < Abyss.Sectors[k]; s++ )
				for ( var t = 0; t < 3; t++ )
				{
					var r = Mathf.Lerp( Abyss.Rings[k], Abyss.Rings[k + 1], 0.35f + 0.15f * t );
					var a = (s + 0.3f + 0.2f * t) * 360f / Abyss.Sectors[k];
					var at = Abyss.Polar( r, a );
					if ( Abyss.InWall( at, 2.5f ) ) continue;
					if ( Abyss.FromMainTunnel( new Vector2( at.X, at.Z ) ) < Abyss.TunnelHalfWidth + 3f ) continue;
					if ( AbyssProps.Solids.Any( p => p.Centre.Flat().DistanceTo( at.Flat() ) < p.Reach + 2f ) ) continue;
					candidates.Add( (at, k) );
				}
		// Five out in the far ring, the rest in the middle one, as spread out as they can be.
		var outer = candidates.Where( c => c.Ring == 2 ).ToList();
		var middle = candidates.Where( c => c.Ring == 1 ).ToList();
		if ( outer.Count > 0 ) Spots.Add( outer[random.Next( outer.Count )].At );
		while ( Spots.Count < Count && candidates.Count > 0 )
		{
			var pool = Spots.Count < 5 && outer.Count > 0 ? outer : middle.Count > 0 ? middle : candidates;
			var best = pool.OrderByDescending( c => Spots.Min( s => s.Flat().DistanceTo( c.At.Flat() ) ) + (float)random.NextDouble() * 4f ).First();
			Spots.Add( best.At );
			pool.Remove( best );
		}
		for ( var i = 0; i < Spots.Count; i++ )
		{
			var key = new KeyPickup { Name = $"Abyss Key {i + 1}", Index = i };
			root.AddChild( key );
			key.GlobalPosition = Spots[i];
			keys.Add( key );
		}
		BuildLamps();
		GD.Print( $"[abyss] keys at {string.Join( ", ", Spots.Select( s => $"({s.X:0}, {s.Z:0}) r {s.Flat().Length():0}" ) )}" );
	}

	/// <summary>
	/// The wreck's captain's keys (issue #73): laid at <see cref="ShipKeys.Spots"/> on the ship, lamps by the hold's
	/// doors, which open with the last key. After the ship and the navmesh bake.
	/// </summary>
	public static void PlaceShip( Node3D level )
	{
		OnShip = true;
		Mask = 0;
		keys.Clear();
		lamps.Clear();
		Spots.Clear();
		LampMaterials();
		foreach ( var (_, local) in ShipKeys.Spots ) Spots.Add( ShipWreck.World( local ) );
		for ( var i = 0; i < Spots.Count; i++ )
		{
			// Under the ship, so it goes with it, but upright in the world (TopLevel).
			var key = new KeyPickup { Name = $"Captain's Key {i + 1}", Index = i, TopLevel = true };
			(ShipWreck.Root ?? level).AddChild( key );
			key.GlobalTransform = new Transform3D( Basis.Identity, Spots[i] + Vector3.Down * 0.15f );
			keys.Add( key );
		}
		ShipKeys.BuildDoors( lamps, lampOff, Gold );
		GD.Print( $"[wreck] captain's keys in the {string.Join( ", ", ShipKeys.Spots.Select( s => s.Room ) )}" );
	}

	static void LampMaterials()
	{
		lampOff ??= new StandardMaterial3D { AlbedoColor = new Color( 0.22f, 0.2f, 0.16f ), Roughness = 0.6f, Metallic = 0.4f };
		lampOn ??= new StandardMaterial3D { AlbedoColor = Gold, EmissionEnabled = true, Emission = Gold, EmissionEnergyMultiplier = 5f };
	}

	/// <summary> A lamp per key round the statue's base, lit one by one as the keys are found. </summary>
	static void BuildLamps()
	{
		if ( AbyssStatue.Root is not { } statue || !GodotObject.IsInstanceValid( statue ) ) return;
		LampMaterials();
		for ( var i = 0; i < Count; i++ )
		{
			var a = i / (float)Count * MathF.Tau + 0.3f;
			var lamp = new MeshInstance3D { Name = $"Key Lamp {i + 1}", Mesh = new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 12, Rings = 6 }, MaterialOverride = lampOff, Position = new Vector3( MathF.Cos( a ) * 4.9f, 0.62f, MathF.Sin( a ) * 4.9f ) };
			statue.AddChild( lamp );
			var light = new OmniLight3D { Name = "Glow", LightColor = Gold, LightEnergy = 0f, OmniRange = 3f, ShadowEnabled = false };
			lamp.AddChild( light );
			lamps.Add( lamp );
		}
	}

	static void LightLamps()
	{
		var lit = 0;
		for ( var i = 0; i < lamps.Count; i++ )
		{
			if ( !GodotObject.IsInstanceValid( lamps[i] ) ) continue;
			var on = i < Found;
			lamps[i].MaterialOverride = on ? lampOn : lampOff;
			if ( lamps[i].GetNodeOrNull<OmniLight3D>( "Glow" ) is { } g ) g.LightEnergy = on ? 1.6f : 0f;
			if ( on ) lit++;
		}
	}

	/// <summary> A player at this screen walked into a key: take it (or, on a joiner, ask the host to). </summary>
	public static void Touch( int index )
	{
		if ( (Mask & (1 << index)) != 0 ) return;
		if ( Net.IsClient ) { Net.Instance?.RequestKey( index ); return; }
		Take( index );
	}

	/// <summary> The host (or offline): the key is taken. </summary>
	public static void Take( int index )
	{
		if ( index < 0 || index >= Count || (Mask & (1 << index)) != 0 ) return;
		SetMask( Mask | (1 << index) );
	}

	/// <summary> Tests and the dev menu: every key taken. </summary>
	public static void TakeAll() { for ( var i = 0; i < Count; i++ ) Take( i ); }

	/// <summary> The host's keys (from the wave state on a joiner): any newly taken go with their effects. </summary>
	public static void SetMask( int mask )
	{
		var fresh = mask & ~Mask;
		if ( fresh == 0 ) return;
		Mask = mask;
		for ( var i = 0; i < keys.Count; i++ )
			if ( (fresh & (1 << i)) != 0 && GodotObject.IsInstanceValid( keys[i] ) ) keys[i].Taken();
		LightLamps();
		if ( OnShip )
		{
			if ( AllFound ) ShipKeys.OpenDoors();
			GameHud.Announce( AllFound ? $"All {Count} captain's keys! The hold doors open" : $"Captain's key {Found} of {Count}", Gold );
			return;
		}
		GameHud.Announce( AllFound ? $"All {Count} keys! The statue stirs" : $"Key {Found} of {Count}", Gold );
	}

	/// <summary> The keys not yet taken (for the HUD's pointer and tests). </summary>
	public static IEnumerable<Vector3> Left()
	{
		for ( var i = 0; i < keys.Count; i++ )
			if ( (Mask & (1 << i)) == 0 && GodotObject.IsInstanceValid( keys[i] ) ) yield return keys[i].GlobalPosition;
	}
}

/// <summary> One of the Abyss's keys: a golden key turning over a rock plinth, a warm light and a faint beam to the roof. </summary>
public partial class KeyPickup : Node3D
{
	static readonly StandardMaterial3D Strongbox = new() { AlbedoColor = new Color( 0.3f, 0.2f, 0.12f ), Metallic = 0.5f, Roughness = 0.5f };
	public int Index;
	Node3D key;
	OmniLight3D glow;
	MeshInstance3D beacon;
	bool gone;
	float spin;

	public override void _Ready()
	{
		var gold = new StandardMaterial3D { AlbedoColor = AbyssKeys.Gold, Metallic = 0.85f, Roughness = 0.25f, EmissionEnabled = true, Emission = AbyssKeys.Gold, EmissionEnergyMultiplier = 1.4f };
		// On the ship a strongbox stands in for the cave's stone plinth.
		var plinth = AbyssKeys.OnShip
			? new MeshInstance3D { Name = "Strongbox", Mesh = new BoxMesh { Size = new Vector3( 0.8f, 0.8f, 0.6f ) }, MaterialOverride = Strongbox, Position = new Vector3( 0f, 0.3f, 0f ) }
			: new MeshInstance3D { Name = "Plinth", Mesh = new CylinderMesh { TopRadius = 0.45f, BottomRadius = 0.7f, Height = 0.9f, RadialSegments = 7, Rings = 1 }, MaterialOverride = AbyssKeys.Stone, Position = new Vector3( 0f, 0.3f, 0f ) };
		AddChild( plinth );
		key = new Node3D { Name = "Key", Position = new Vector3( 0f, 1.55f, 0f ) };
		AddChild( key );
		void Part( Mesh mesh, Vector3 at, Vector3 rot = default ) => key.AddChild( new MeshInstance3D { Mesh = mesh, MaterialOverride = gold, Position = at, Rotation = rot } );
		// An old key, stood on end: a ring bow on top, a shaft, two teeth.
		Part( new TorusMesh { InnerRadius = 0.11f, OuterRadius = 0.2f, Rings = 20, RingSegments = 8 }, new Vector3( 0f, 0.32f, 0f ), new Vector3( MathF.PI / 2f, 0f, 0f ) );
		Part( new SphereMesh { Radius = 0.06f, Height = 0.12f }, new Vector3( 0f, 0.32f, 0f ) );
		Part( new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.045f, Height = 0.62f, RadialSegments = 8 }, new Vector3( 0f, -0.15f, 0f ) );
		Part( new BoxMesh { Size = new Vector3( 0.16f, 0.07f, 0.05f ) }, new Vector3( 0.1f, -0.36f, 0f ) );
		Part( new BoxMesh { Size = new Vector3( 0.12f, 0.06f, 0.05f ) }, new Vector3( 0.08f, -0.24f, 0f ) );
		key.Scale = Vector3.One * 1.5f;
		glow = new OmniLight3D { Name = "Glow", LightColor = AbyssKeys.Gold, LightEnergy = 2.2f, OmniRange = 7f, ShadowEnabled = false, LightVolumetricFogEnergy = 0.6f, Position = new Vector3( 0f, 1.6f, 0f ) };
		AddChild( glow );
		// A faint shaft of light up to the roof: seen over the maze walls.
		var beam = new StandardMaterial3D
		{
			AlbedoColor = AbyssKeys.Gold with { A = 0.035f }, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add, CullMode = BaseMaterial3D.CullModeEnum.Disabled, DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
		};
		beam.SetMeta( "no_caustics", true );
		// Up to the cave roof; on the ship a short shaft to the ceiling.
		var height = AbyssKeys.OnShip ? 3.5f : Abyss.RoofAt( GlobalPosition.X, GlobalPosition.Z ) - GlobalPosition.Y;
		beacon = new MeshInstance3D { Name = "Beacon", Mesh = new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.2f, Height = height, RadialSegments = 12, Rings = 1, CapTop = false, CapBottom = false }, MaterialOverride = beam, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3( 0f, height * 0.5f, 0f ) };
		AddChild( beacon );
	}

	public override void _Process( double delta )
	{
		if ( gone ) return;
		var dt = (float)delta;
		spin += dt * 1.3f;
		var now = (float)Clock.Now;
		key.Rotation = new Vector3( 0f, spin, 0.15f * MathF.Sin( now * 0.9f + Index ) );
		key.Position = new Vector3( 0f, 1.55f + 0.12f * MathF.Sin( now * 1.7f + Index * 2f ), 0f );
		glow.LightEnergy = 2.2f + 0.5f * MathF.Sin( now * 3f + Index );
		if ( PlayerSurvivor.Local is { IsAlive: true } me )
		{
			var p = me.RealPosition;
			if ( p.Flat().DistanceTo( GlobalPosition.Flat() ) < AbyssKeys.Reach && MathF.Abs( p.Y - GlobalPosition.Y ) < 2.5f ) AbyssKeys.Touch( Index );
		}
	}

	/// <summary> Taken: a flash and a ring of light, and a spark of gold flies off to the statue. </summary>
	public void Taken()
	{
		if ( gone ) return;
		gone = true;
		var at = key.GlobalPosition;
		Sfx.Play( "mantis_bell", at, 1f, 1.3f );
		Sfx.Play( "lamp_focus", at, 0.8f, 1.1f );
		for ( var i = 0; i < 14; i++ ) WaterBubble.Create( at + Rng.InSphere( 0.5f ), Rng.Float( 0.2f, 0.5f ), Rng.Float( 0f, 0.2f ), Rng.Float( 0.6f, 1.3f ) );
		foreach ( var p in PlayerSurvivor.All )
			if ( p.IsAlive && p.RealPosition.DistanceTo( at ) < 8f ) p.Juice?.Shake( 0.25f );
		key.Visible = false;
		beacon.Visible = false;
		var flashMat = new StandardMaterial3D { AlbedoColor = AbyssKeys.Gold with { A = 0.8f }, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add };
		var flash = new MeshInstance3D { Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 16, Rings = 8 }, MaterialOverride = flashMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = key.Position, Scale = Vector3.One * 0.3f };
		AddChild( flash );
		var spark = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 10, Rings = 5 }, MaterialOverride = new StandardMaterial3D { AlbedoColor = AbyssKeys.Gold, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, TopLevel = true };
		AddChild( spark );
		spark.GlobalPosition = at;
		var sparkLight = new OmniLight3D { LightColor = AbyssKeys.Gold, LightEnergy = 3f, OmniRange = 5f, ShadowEnabled = false };
		spark.AddChild( sparkLight );
		var statue = AbyssKeys.Target is var target && target != Vector3.Zero ? target : at;
		var tween = CreateTween().SetParallel();
		tween.TweenProperty( flash, "scale", Vector3.One * 2.6f, 0.35f ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Cubic );
		tween.TweenProperty( flashMat, "albedo_color:a", 0f, 0.45f );
		tween.TweenProperty( glow, "light_energy", 0f, 0.8f );
		// The spark arcs up and over the walls to the statue.
		var mid = at.Lerp( statue, 0.5f ) + Vector3.Up * (AbyssKeys.OnShip ? 3f : 14f);
		var flight = CreateTween();
		flight.TweenMethod( Callable.From<float>( t =>
		{
			if ( !IsInstanceValid( spark ) ) return;
			var a = at.Lerp( mid, t );
			var b = mid.Lerp( statue, t );
			spark.GlobalPosition = a.Lerp( b, t );
		} ), 0f, 1f, 1.8f ).SetTrans( Tween.TransitionType.Sine ).SetEase( Tween.EaseType.InOut );
		flight.TweenCallback( Callable.From( () =>
		{
			Sfx.Play( "lamp_focus", statue, 0.7f, 0.8f );
			if ( IsInstanceValid( spark ) ) spark.QueueFree();
			if ( IsInstanceValid( flash ) ) flash.QueueFree();
		} ) );
	}
}
