using Godot;

public enum RelicId { SirensPearl, DrownedDoubloon, AnglersLantern, KrakenInkSac, HermitsShell, PufferfishSpine, SharkTooth, EelsSpark, LighthouseLens, Lifebuoy }

/// <summary>
/// Relics (user's picks): trinkets from the wreck's rare loot rooms, each with one small lasting effect. They are this
/// machine's own robot's (never shared online: each machine rolls and keeps its own), a robot carries at most
/// <see cref="Max"/>, and a third found is swapped for one held (<see cref="LootRoom"/>). A new run clears them.
/// The effects hook in where the game already works: shots and hits on creatures (<see cref="OnHit"/>, from
/// NetCreatures' intercepts), kills (<see cref="PlayerSurvivor.RewardHit"/>), points (<see cref="PlayerSurvivor.AddPoints"/>),
/// hits taken (<see cref="PlayerPerks"/>' Absorb), the hip lantern, pings and revives.
/// </summary>
public static class Relics
{
	public const int Max = 2;
	public const float PearlHeal = 5f, DoubloonBonus = 0.15f, LanternReach = 2f;
	public const float InkBelow = 0.25f, InkTime = 3f;
	public const float ShellAfter = 1f, ShellCut = 0.3f;
	public const float SpineDamage = 15f, SpineReach = 4f, SpineShove = 1.2f;
	public const float ToothBelow = 0.3f, ToothBonus = 0.25f;
	public const int SparkEvery = 10, SparkTargets = 2;
	public const float SparkReach = 8f;
	public const float LensTime = 5f, LensBonus = 0.1f;
	public const float BuoyReviveSpeed = 2f, BuoyShare = 0.6f;

	public record Def( RelicId Id, string Name, string Text, Color Colour, bool OnlineOnly = false );

	public static readonly Def[] All =
	{
		new( RelicId.SirensPearl, "Siren's Pearl", "Kills heal 5", new Color( 0.95f, 0.9f, 1f ) ),
		new( RelicId.DrownedDoubloon, "Drowned Doubloon", "+15% points", new Color( 1f, 0.78f, 0.25f ) ),
		new( RelicId.AnglersLantern, "Angler's Lantern", "A hip lantern that reaches twice as far", new Color( 0.5f, 1f, 0.6f ) ),
		new( RelicId.KrakenInkSac, "Kraken Ink Sac", "Under 25% health: ink, enemies lose you for 3 s (once a wave)", new Color( 0.35f, 0.2f, 0.5f ) ),
		new( RelicId.HermitsShell, "Hermit's Shell", "Stand still 1 s: 30% less damage until you move", new Color( 0.95f, 0.55f, 0.45f ) ),
		new( RelicId.PufferfishSpine, "Pufferfish Spine", "Enemies that hit you up close take 15 and are knocked back", new Color( 1f, 0.85f, 0.35f ) ),
		new( RelicId.SharkTooth, "Shark Tooth Necklace", "+25% damage to enemies under 30% health", new Color( 0.92f, 0.92f, 0.85f ) ),
		new( RelicId.EelsSpark, "Eel's Spark", "Every 10th hit zaps 2 enemies near it", new Color( 0.4f, 0.85f, 1f ) ),
		new( RelicId.LighthouseLens, "Lighthouse Lens", "Pinged enemies take 10% more from teammates for 5 s", new Color( 1f, 0.95f, 0.6f ), true ),
		new( RelicId.Lifebuoy, "Lifebuoy", "Revive twice as fast; they get up with 60%", new Color( 1f, 0.4f, 0.3f ), true ),
	};

	public static Def Of( RelicId id ) => All[(int)id];
	/// <summary> Its HUD icon (`relic_<id>.png` with the pickups, `Tools/godot/make_relic_icons.py`). </summary>
	public static Texture2D Icon( RelicId id ) => PerkPickup.Icon( "relic_" + id.ToString().ToLowerInvariant() );

	static readonly List<RelicId> held = new();
	public static IReadOnlyList<RelicId> Held => held;
	public static bool Has( RelicId id ) => held.Contains( id );
	public static bool Full => held.Count >= Max;
	/// <summary> Tests: effects that fired. </summary>
	public static int Heals, Inks, Spines, Sparks, ToothHits, ShellHits, LensHits;

	/// <summary> Relics that could come out of a chest here: none already held, the team ones only online. </summary>
	public static List<RelicId> Pool()
	{
		var list = new List<RelicId>();
		foreach ( var d in All ) if ( !held.Contains( d.Id ) && (!d.OnlineOnly || Net.Online) ) list.Add( d.Id );
		return list;
	}

	/// <summary> Takes a relic (with room for it). </summary>
	public static bool Take( RelicId id )
	{
		if ( held.Contains( id ) || Full ) return false;
		held.Add( id );
		Changed();
		return true;
	}

	/// <summary> Swaps the relic in `slot` for `id`; returns the one let go. </summary>
	public static RelicId Swap( int slot, RelicId id )
	{
		var old = held[slot];
		held[slot] = id;
		Changed();
		return old;
	}

	public static void Clear() { held.Clear(); hits = 0; inkWave = -1; marks.Clear(); Changed(); }

	static void Changed()
	{
		if ( PlayerSurvivor.Local?.Controller is { } c ) RelicDriver.Ensure( c );
		GD.Print( $"[relics] held: {string.Join( ", ", held.Select( r => Of( r ).Name ) )}" );
	}

	// ---- Hits dealt (the local robot's, before they are sent or land) ----

	static int hits;
	static bool sparking;

	/// <summary>
	/// A hit by this machine's own robot on a creature, before it lands (or is sent to the host): the Shark Tooth and the
	/// Lighthouse Lens raise it; a shot counts toward the Eel's Spark.
	/// </summary>
	public static void OnHit( Creature c, ref float damage, Node attacker, bool shot )
	{
		var mine = attacker switch { PlayerSurvivor s => s.Controller, PlayerController pc => pc, _ => null };
		if ( mine is null || mine.IsRemote || !GodotObject.IsInstanceValid( c ) || !c.IsEnemy || c.IsDead ) return;
		if ( held.Count == 0 && marks.Count == 0 ) return;
		if ( Has( RelicId.SharkTooth ) && c.Health is { } h && h.Fraction < ToothBelow ) { damage *= 1f + ToothBonus; ToothHits++; }
		if ( marks.TryGetValue( c, out var m ) && m.Peer != Net.Me && Clock.Real < m.Until ) { damage *= 1f + LensBonus; LensHits++; }
		if ( shot && !sparking && Has( RelicId.EelsSpark ) && ++hits % SparkEvery == 0 ) Spark( c, mine );
	}

	public static float SparkDamage => 20f + 3f * (WaveDirector.Current?.Wave ?? 1);

	static void Spark( Creature from, PlayerController by )
	{
		var at = from.GlobalPosition + Vector3.Up * 0.8f;
		var near = Creature.Everyone.Where( x => x != from && x.IsEnemy && !x.IsDead && GodotObject.IsInstanceValid( x ) && x.GlobalPosition.DistanceTo( at ) < SparkReach )
			.OrderBy( x => x.GlobalPosition.DistanceSquaredTo( at ) ).Take( SparkTargets ).ToList();
		Sparks++;
		var scene = by.GetTree().CurrentScene;
		LightningArc.Spark( scene, at );
		sparking = true;
		try
		{
			foreach ( var x in near )
			{
				var to = SkillFx.NearestPart( x, at );
				LightningArc.Spawn( scene, at, to );
				LightningArc.Spark( scene, to );
				PlayerPerks.Hurt( x, SparkDamage, to, at, by );
			}
		}
		finally { sparking = false; }
		Sfx.Play( "eel_pulse", at, 0.6f, Rng.Float( 1.1f, 1.3f ) );
	}

	// ---- Kills and points ----

	public static void OnKill( PlayerSurvivor by )
	{
		if ( by?.Controller is not { IsRemote: false } || !Has( RelicId.SirensPearl ) || !by.IsAlive ) return;
		by.Health.Heal( PearlHeal );
		Heals++;
	}

	public static int Points( PlayerSurvivor to, int amount ) =>
		to?.Controller is { IsRemote: false } && Has( RelicId.DrownedDoubloon ) ? (int)MathF.Round( amount * (1f + DoubloonBonus) ) : amount;

	// ---- Hits taken (PlayerPerks' Absorb, on the robot's own machine) ----

	public static float Absorb( PlayerController me, PlayerSurvivor survivor, DamageInfo damage )
	{
		if ( me is null || me.IsRemote || held.Count == 0 || damage.Attacker is PlayerAfflictions ) return damage.Damage;
		if ( Has( RelicId.HermitsShell ) && !damage.Pierce && ShellUp( me ) ) { damage.Damage *= 1f - ShellCut; ShellHits++; }
		if ( Has( RelicId.PufferfishSpine ) && damage.Attacker is Creature { IsEnemy: true, IsDead: false } hitter && GodotObject.IsInstanceValid( hitter )
			&& hitter.GlobalPosition.DistanceTo( me.GlobalPosition ) < SpineReach )
		{
			Spines++;
			var at = SkillFx.NearestPart( hitter, me.GlobalPosition + Vector3.Up );
			PlayerPerks.Hurt( hitter, SpineDamage, at, me.GlobalPosition + Vector3.Up, me );
			if ( hitter.Pullable && !hitter.IsDead ) hitter.Pull( (hitter.GlobalPosition - me.GlobalPosition).Flat().SafeNormal() * SpineShove );
			Sfx.Play( "puffer_tick", at, 0.5f, 1.4f );
		}
		return damage.Damage;
	}

	/// <summary> Hermit's Shell: still for a second, and it holds until the robot moves again. </summary>
	public static bool ShellUp( PlayerController me ) => me is not null && Has( RelicId.HermitsShell ) && me.GetNodeOrNull<Jetpack>( "Jetpack" ) is { StillFor: >= ShellAfter };

	static int inkWave = -1;

	/// <summary> The Kraken Ink Sac: a hit took the robot under a quarter health. Once a wave. </summary>
	public static void Hurt( PlayerSurvivor me, float before )
	{
		if ( !Has( RelicId.KrakenInkSac ) || me?.Controller is not { IsRemote: false } c || !me.IsAlive ) return;
		var max = me.Health.MaxHealth;
		if ( before < max * InkBelow || me.Health.Current >= max * InkBelow ) return;
		var wave = WaveDirector.Current?.Wave ?? 0;
		if ( inkWave == wave ) return;
		inkWave = wave;
		Inks++;
		InkCloud.Spawn( c, me );
	}

	// ---- The Lighthouse Lens: pinged enemies, on every machine ----

	sealed record Pinged( long Peer, double Until );
	static readonly Dictionary<Creature, Pinged> marks = new();

	/// <summary> A ping from a player with the Lens landed on an enemy. </summary>
	public static void Mark( Creature c, long peer )
	{
		if ( c is null || !GodotObject.IsInstanceValid( c ) ) return;
		foreach ( var k in marks.Keys.Where( k => !GodotObject.IsInstanceValid( k ) || k.IsDead ).ToList() ) marks.Remove( k );
		marks[c] = new Pinged( peer, Clock.Real + LensTime );
	}

	public static bool Marked( Creature c ) => marks.TryGetValue( c, out var m ) && Clock.Real < m.Until;

	// ---- The Lifebuoy ----

	public static float ReviveSpeed( PlayerController me ) => me is { IsRemote: false } && Has( RelicId.Lifebuoy ) ? BuoyReviveSpeed : 1f;
	public static float ReviveShare( PlayerController me, float share ) => me is { IsRemote: false } && Has( RelicId.Lifebuoy ) ? BuoyShare : share;
}

/// <summary>
/// Keeps the local robot's relics working each frame: the Angler's Lantern (a hip lantern twice as far, carried out of
/// the Abyss too while held), the Kraken Ink Sac's watch on health, the Hermit's Shell's glow.
/// </summary>
public partial class RelicDriver : Node
{
	PlayerController controller;
	PlayerSurvivor survivor;
	float lastHealth = -1f;
	OmniLight3D shellGlow;

	public static void Ensure( PlayerController c )
	{
		if ( c is null || c.GetNodeOrNull<RelicDriver>( "RelicDriver" ) is not null ) return;
		c.AddChild( new RelicDriver { Name = "RelicDriver", controller = c } );
	}

	public override void _Process( double delta )
	{
		if ( !IsInstanceValid( controller ) || controller.IsRemote ) return;
		survivor ??= controller.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" );
		if ( survivor?.Health is not { } h ) return;
		// The ink sac: health crossing under a quarter.
		if ( lastHealth >= 0f && h.Current < lastHealth ) Relics.Hurt( survivor, lastHealth );
		lastHealth = h.Current;
		// The lantern: carried everywhere while held; out of the Abyss without it, it goes.
		var lantern = controller.GetNodeOrNull<HipLantern>( HipLantern.NodeName );
		if ( Relics.Has( RelicId.AnglersLantern ) ) HipLantern.Ensure( controller );
		else if ( lantern is not null && SeaTerrain.Area != SeaTerrain.Caves ) { controller.RemoveChild( lantern ); lantern.QueueFree(); }
		// The shell: a faint warm glow while it is up.
		var up = Relics.ShellUp( controller );
		if ( up && shellGlow is null )
		{
			shellGlow = new OmniLight3D { Name = "Shell Glow", LightColor = Relics.Of( RelicId.HermitsShell ).Colour, LightEnergy = 0.6f, OmniRange = 2.2f, ShadowEnabled = false, Position = Vector3.Up * 0.9f };
			controller.AddChild( shellGlow );
		}
		if ( shellGlow is not null ) shellGlow.Visible = up;
	}
}

/// <summary>
/// The Kraken Ink Sac's cloud: a burst of black ink where the robot was. While it hangs, enemies go for it
/// (`PlayerSurvivor.WorldPosition` is here) and their hits aimed at it don't land.
/// </summary>
public partial class InkCloud : DecoyBase
{
	float age;
	public override bool Gone => age >= Relics.InkTime;
	public override void Struck() { }

	public static void Spawn( PlayerController owner, PlayerSurvivor survivor )
	{
		var cloud = new InkCloud { Name = "Ink Cloud" };
		owner.GetTree().CurrentScene.AddChild( cloud );
		cloud.GlobalPosition = owner.GlobalPosition + Vector3.Up * 0.9f;
		if ( survivor.Decoy is null || !IsInstanceValid( survivor.Decoy ) || survivor.Decoy.Gone ) survivor.Decoy = cloud;
		var ink = new CpuParticles3D
		{
			Name = "Ink", OneShot = true, Amount = 70, Lifetime = Relics.InkTime, Explosiveness = 0.9f,
			Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 4, Material = new StandardMaterial3D
			{
				AlbedoColor = new Color( 0.05f, 0.03f, 0.08f, 0.55f ), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Disabled,
			} },
			Direction = Vector3.Up, Spread = 180f, InitialVelocityMin = 1.5f, InitialVelocityMax = 4f, Gravity = Vector3.Zero,
			ScaleAmountMin = 0.8f, ScaleAmountMax = 2.4f,
		};
		ink.DampingMin = 2f;
		ink.DampingMax = 3f;
		cloud.AddChild( ink );
		ink.Emitting = true;
		Sfx.Play( "bubble_burst", cloud.GlobalPosition, 0.8f, 0.6f );
	}

	public override void _Process( double delta )
	{
		age += (float)delta;
		if ( age > Relics.InkTime + 0.5f ) QueueFree();
	}
}

/// <summary> A relic's little model: a glowing trinket that bobs and turns (on a chest, and in the tests' pictures). </summary>
public static class RelicLook
{
	public static Node3D Build( Node3D parent, RelicId id )
	{
		var def = Relics.Of( id );
		var root = new Node3D { Name = $"Relic {def.Name}" };
		parent.AddChild( root );
		var paint = new StandardMaterial3D { AlbedoColor = def.Colour, Roughness = 0.25f, Metallic = 0.3f, EmissionEnabled = true, Emission = def.Colour, EmissionEnergyMultiplier = 0.9f };
		var dark = new StandardMaterial3D { AlbedoColor = new Color( 0.12f, 0.1f, 0.09f ), Roughness = 0.6f };
		var gold = new StandardMaterial3D { AlbedoColor = new Color( 1f, 0.78f, 0.25f ), Metallic = 1f, Roughness = 0.3f };
		Mesh Ball( float r ) => new SphereMesh { Radius = r, Height = r * 2f, RadialSegments = 16, Rings = 8 };
		Mesh Cone( float r, float h ) => new CylinderMesh { TopRadius = 0f, BottomRadius = r, Height = h, RadialSegments = 12, Rings = 1 };
		switch ( id )
		{
			case RelicId.SirensPearl:
				GunKit.Part( root, new CylinderMesh { TopRadius = 0.2f, BottomRadius = 0.16f, Height = 0.05f, RadialSegments = 16 }, dark, Vector3.Zero );
				GunKit.Part( root, Ball( 0.13f ), paint, new Vector3( 0f, 0.13f, 0f ) );
				break;
			case RelicId.DrownedDoubloon:
				GunKit.Part( root, new CylinderMesh { TopRadius = 0.2f, BottomRadius = 0.2f, Height = 0.04f, RadialSegments = 20 }, paint, new Vector3( 0f, 0.2f, 0f ), new Basis( Vector3.Right, MathF.PI * 0.5f ) );
				break;
			case RelicId.AnglersLantern:
				GunKit.Part( root, new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.02f, Height = 0.3f }, dark, new Vector3( 0f, 0.15f, 0f ) );
				GunKit.Part( root, Ball( 0.1f ), paint, new Vector3( 0f, 0.34f, 0f ) );
				break;
			case RelicId.KrakenInkSac:
				GunKit.Part( root, Ball( 0.16f ), paint, new Vector3( 0f, 0.16f, 0f ), Basis.FromScale( new Vector3( 1f, 1.25f, 1f ) ) );
				GunKit.Part( root, Cone( 0.05f, 0.14f ), paint, new Vector3( 0f, 0.38f, 0f ) );
				break;
			case RelicId.HermitsShell:
				for ( var i = 0; i < 4; i++ )
					GunKit.Part( root, Ball( 0.17f - i * 0.035f ), paint, new Vector3( i * 0.05f, 0.14f + i * 0.07f, 0f ) );
				break;
			case RelicId.PufferfishSpine:
				GunKit.Part( root, Cone( 0.04f, 0.45f ), paint, new Vector3( 0f, 0.22f, 0f ) );
				break;
			case RelicId.SharkTooth:
				GunKit.Part( root, new TorusMesh { InnerRadius = 0.17f, OuterRadius = 0.19f, Rings = 24, RingSegments = 6 }, dark, new Vector3( 0f, 0.3f, 0f ), new Basis( Vector3.Right, MathF.PI * 0.5f ) );
				GunKit.Part( root, Cone( 0.07f, 0.2f ), paint, new Vector3( 0f, 0.05f, 0f ), new Basis( Vector3.Right, MathF.PI ) );
				break;
			case RelicId.EelsSpark:
				GunKit.Part( root, new PrismMesh { Size = new Vector3( 0.18f, 0.4f, 0.06f ) }, paint, new Vector3( 0f, 0.22f, 0f ) );
				break;
			case RelicId.LighthouseLens:
				GunKit.Part( root, new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.16f, Height = 0.06f, RadialSegments = 20 }, gold, new Vector3( 0f, 0.2f, 0f ), new Basis( Vector3.Right, MathF.PI * 0.5f ) );
				GunKit.Part( root, new CylinderMesh { TopRadius = 0.13f, BottomRadius = 0.13f, Height = 0.07f, RadialSegments = 20 }, paint, new Vector3( 0f, 0.2f, 0f ), new Basis( Vector3.Right, MathF.PI * 0.5f ) );
				break;
			case RelicId.Lifebuoy:
				GunKit.Part( root, new TorusMesh { InnerRadius = 0.1f, OuterRadius = 0.2f, Rings = 24, RingSegments = 10 }, paint, new Vector3( 0f, 0.22f, 0f ), new Basis( Vector3.Right, MathF.PI * 0.5f ) );
				break;
		}
		root.AddChild( new OmniLight3D { Name = "Glow", LightColor = def.Colour, LightEnergy = 0.8f, OmniRange = 2f, ShadowEnabled = false, Position = Vector3.Up * 0.3f } );
		return root;
	}
}
