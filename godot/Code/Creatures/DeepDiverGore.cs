using Godot;

/// <summary>
/// What shooting the Deep Diver does to it (user's ask: fire, destruction, bleeding). Every hit on the suit leaves a hole that
/// spurts green goo in beats and streams air bubbles out of the canvas; brass hits dent the helmet and ring. As its health
/// falls it comes apart in stages (<see cref="Stages"/>): bolts and wing nuts pop off the corselet and a gash tears open in
/// the canvas showing the alien flesh inside; the helmet lamp shorts out in sparks and catches fire; a side port bursts and
/// the tank ruptures and burns, dropping burning oil as it walks (<see cref="GreekFire"/>, hurts on the host); the belt
/// jars smash and spill their specimens, a sleeve tears open, and it bleeds a trail. Dead, the helmet is blown off its
/// shoulders and the suit bursts. Every machine runs this from its own copy's health and hits.
/// </summary>
public partial class DeepDiver
{
	sealed class Hole { public Node3D At; public TimeSince Age; public float Life; public bool Gash; }
	readonly List<Hole> holes = new();
	TimeSince sinceBeat, sinceHole, sinceSpark, sinceDrip, sinceFireDrop;
	int stage;
	const int MaxHoles = 16;
	/// <summary> The health fractions where it next comes apart a bit more. </summary>
	public static readonly float[] Stages = { 0.8f, 0.6f, 0.4f, 0.2f };
	static readonly Color Flesh = new( 0.78f, 0.42f, 0.5f );
	static readonly Color FleshDeep = new( 0.3f, 0.06f, 0.2f );

	/// <summary> Tests: holes bleeding now, stages it has come apart through, fires burning on it. </summary>
	public int BleedingHoles => holes.Count( h => IsInstanceValid( h.At ) );
	public int Stage => stage;
	public int Fires => fires.Count( f => IsInstanceValid( f ) );
	readonly List<DiverFlame> fires = new();
	bool lampOut, tankBurning, bleedingOut;
	Node3D lampNode;

	/// <summary> A shot landed: a hole in the canvas or a dent in the brass, and maybe the next stage of coming apart. </summary>
	void Wound( int index, Vector3 position, Vector3 direction )
	{
		var outward = -direction.SafeNormal();
		var on = PartNode( index, position );
		if ( index is HelmetIndex or TankIndex or BootIndex or GlassIndex )
		{
			// Brass: a ring, sparks, and a dent where it struck.
			Sfx.Play( "shield_block", position, 0.35f, Rng.Float( 0.6f, 0.8f ) );
			if ( sinceSpark > 0.05f ) { sinceSpark = 0f; Sparks( position, outward, 6 ); }
			return;
		}
		if ( on is null || sinceHole < 0.08f ) return;
		sinceHole = 0f;
		// A hole in the canvas: goo in beats, air bubbling out.
		var hole = CreatureGore.AddStump( on, position, outward, Rng.Float( 14f, 22f ), CanvasDark, Goo, 5f );   // (inches: a giant takes big holes)
		if ( hole is null ) return;
		holes.Add( new Hole { At = hole, Age = 0f, Life = Rng.Float( 4f, 7f ) } );
		gore?.GooBurst( position, outward, Goo, 6, 300f, 2.2f );
		while ( holes.Count( h => !h.Gash ) > MaxHoles )
		{
			var oldest = holes.First( h => !h.Gash );
			if ( IsInstanceValid( oldest.At ) ) oldest.At.QueueFree();
			holes.Remove( oldest );
		}
	}

	/// <summary> The limb a hit sphere hangs on (where a hole is pinned so it moves with it). </summary>
	Node3D PartNode( int index, Vector3 near )
	{
		CreaturePart best = null;
		var bestD = float.MaxValue;
		foreach ( var p in CreaturePart.All )
		{
			if ( p.Creature != this || p.Index != index || !IsInstanceValid( p ) ) continue;
			var d = p.GlobalPosition.DistanceSquaredTo( near );
			if ( d < bestD ) { bestD = d; best = p; }
		}
		return best?.GetParent() as Node3D;
	}

	/// <summary> A shower of sparks: hot bright drops spraying off a point. </summary>
	static void Sparks( Vector3 at, Vector3 dir, int count )
	{
		for ( var i = 0; i < count; i++ )
			GooDroplet.Spawn( at, (dir.SafeNormal() + Rng.InSphere( 0.8f )).SafeNormal() * Rng.Float( 3f, 8f ), i % 3 == 0 ? new Color( 1f, 1f, 0.7f ) : new Color( 1f, 0.6f, 0.15f ), Rng.Float( 0.3f, 0.6f ), 0.5f );
	}


	/// <summary> After a hit: has it lost enough to come apart a little more. </summary>
	void ComeApart( Vector3 position, Vector3 direction )
	{
		while ( stage < Stages.Length && health.Fraction <= Stages[stage] )
		{
			switch ( stage )
			{
				case 0: PopBolts(); Gash( chest, new Vector3( -1.3f, -1f, -2.55f ), new Vector3( -0.3f, 0f, -1f ), 2f ); break;
				case 1: ShortLamp(); Gash( shoulders[0], new Vector3( 0f, -2.2f, -1.2f ), new Vector3( -0.2f, 0f, -1f ), 1.3f ); break;
				case 2: BurstPort(); RuptureTank(); break;
				case 3: SmashJars(); Gash( thighs[1], new Vector3( 0f, -2f, -1.3f ), new Vector3( 0.2f, 0f, -1f ), 1.3f ); bleedingOut = true; break;
			}
			stage++;
			Sfx.Play( "hull_groan", ChestAt, 1.2f, 0.7f + 0.1f * stage );
			foreach ( var p in PlayerSurvivor.All ) if ( p.IsAlive && p.RealPosition.DistanceTo( ChestAt ) < 30f ) p.Juice?.Shake( 0.25f );
		}
	}

	/// <summary> A rip in the canvas: torn flaps round a wet wound of the alien inside, pumping goo for good. </summary>
	void Gash( Node3D on, Vector3 local, Vector3 normal, float size )
	{
		if ( on is null || !IsInstanceValid( on ) ) return;
		var at = on.ToGlobal( local );
		var outward = (on.GlobalBasis.Orthonormalized() * normal).Normalized();
		var wound = new Node3D { Name = "Gash" };
		on.AddChild( wound );
		wound.GlobalTransform = new Transform3D( UpAlong( outward ), at );
		// Sunk into the suit: a dark wet hole, raw pink flesh round it with green veins, the canvas flaps peeled back flat.
		var flesh = Sculpt.Paint( Flesh, 0.25f );
		var deep = Sculpt.Paint( FleshDeep, 0.2f );
		var vein = Sculpt.Glow( Goo, 1.2f );
		SmoothKit.Ball( wound, Vector3.Down * 0.05f, new Vector3( size * 2.1f, size * 0.35f, size * 1.4f ), flesh, null, "Flesh" );
		SmoothKit.Ball( wound, Vector3.Up * 0.02f, new Vector3( size * 1.3f, size * 0.3f, size * 0.75f ), deep, null, "Flesh Deep" );
		for ( var k = 0; k < 4; k++ )
		{
			var a0 = Rng.Float( 0f, MathF.Tau );
			var from = new Vector3( MathF.Cos( a0 ) * size * 0.75f, 0.12f, MathF.Sin( a0 ) * size * 0.55f );
			Sculpt.Limb( wound, from, from * 1.35f + new Vector3( Rng.Float( -0.2f, 0.2f ), 0.05f, Rng.Float( -0.2f, 0.2f ) ), 0.05f, 0.03f, vein, "Vein" );
		}
		// Torn canvas: pointed flaps of the suit's own cloth round the rim, peeled back flat along the surface.
		for ( var k = 0; k < 11; k++ )
		{
			var a = (k + Rng.Float( -0.25f, 0.25f )) / 11f * MathF.Tau;
			var dir = new Vector3( MathF.Cos( a ), 0f, MathF.Sin( a ) * 0.72f );
			var rim = dir * size * 1.02f + Vector3.Up * 0.05f;
			Sculpt.Cone( wound, rim, rim + dir * size * Rng.Float( 0.3f, 0.55f ) + Vector3.Up * Rng.Float( 0.02f, 0.15f ), size * Rng.Float( 0.16f, 0.24f ), k % 3 == 0 ? canvasDarkMat : canvasMat, 3, "Flap" );
		}
		// A frayed lip of darker canvas right at the edge.
		var lip = new MeshInstance3D { Name = "Lip", Mesh = new TorusMesh { InnerRadius = size * 0.92f, OuterRadius = size * 1.08f, Rings = 24, RingSegments = 6 }, MaterialOverride = canvasDarkMat };
		wound.AddChild( lip );
		lip.Scale = new Vector3( 1f, 0.4f, 0.72f );
		holes.Add( new Hole { At = wound, Age = 0f, Life = 999f, Gash = true } );
		gore?.GooBurst( at, outward, Goo, 24, 380f, 1.8f );
		gore?.GooSpray( at, outward, 6, Goo, 320f, 1f, 2.2f );
		GibKit.Chips( Gibs, at, outward, -outward, 0.25f, 3, 1f );
		Sfx.Play( "gib", at, 1f, 0.6f );
	}

	/// <summary> Bolts and wing nuts ping off the corselet. </summary>
	void PopBolts()
	{
		var nuts = chest.FindChildren( "Wing Nut", "", true, false ).OfType<MeshInstance3D>().Concat( chest.FindChildren( "Bolt", "", true, false ).OfType<MeshInstance3D>() ).Where( m => m.Visible ).OrderBy( _ => Rng.Float() ).Take( 7 ).ToList();
		foreach ( var n in nuts ) Fling( n, Rng.Float( 4f, 7f ) );
		Sfx.Play( "shell_eject", ChestAt + Vector3.Up * 2f, 1f, 0.7f );
	}

	/// <summary> A piece of the suit flies off as a loose brass gib. </summary>
	void Fling( MeshInstance3D piece, float speed )
	{
		if ( !IsInstanceValid( piece ) ) return;
		var at = piece.GlobalTransform;
		var copy = new MeshInstance3D { Name = "Diver Piece", Mesh = piece.Mesh, MaterialOverride = piece.MaterialOverride };
		var holder = new Node3D { Name = "Diver Piece" };
		GetTree().CurrentScene.AddChild( holder );
		holder.GlobalPosition = at.Origin;
		holder.AddChild( copy );
		copy.GlobalTransform = at;
		piece.Visible = false;
		var away = (at.Origin - ChestAt).SafeNormal();
		Gib.Attach( holder, gore, 0.25f / U.In, 20f, 2f, (away + Vector3.Up * 0.6f).SafeNormal() * speed, Goo );
	}

	/// <summary> The helmet lamp shorts: a shower of sparks, the light dies, and it catches fire. </summary>
	void ShortLamp()
	{
		if ( lampOut || helmet is null ) return;
		lampOut = true;
		lampNode = helmet.GetNodeOrNull<Node3D>( "Lamp Lens" );
		var at = lampNode?.GlobalPosition ?? PortholeAt + Vector3.Up * 2f;
		foreach ( var l in helmet.GetChildren().OfType<SpotLight3D>() ) l.Visible = false;
		if ( lampNode is MeshInstance3D lens ) lens.MaterialOverride = Sculpt.Paint( new Color( 0.15f, 0.13f, 0.1f ), 0.4f );
		Sparks( at, Vector3.Up, 24 );
		Sfx.Play( "eel_discharge", at, 1f, 0.8f );
		fires.Add( DiverFlame.On( helmet, helmet.ToLocal( at ) + new Vector3( 0f, 0.5f, 0f ), 2.2f ) );
	}

	/// <summary> A side port's glass bursts out. </summary>
	void BurstPort()
	{
		var port = helmet?.FindChildren( "Side Port Glass", "", true, false ).OfType<MeshInstance3D>().FirstOrDefault( m => m.Visible );
		if ( port is null ) return;
		var at = port.GlobalPosition;
		Fling( port, 6f );
		gore?.GooBurst( at, (at - PortholeAt).SafeNormal(), new Color( 0.7f, 0.95f, 0.9f ), 14, 300f, 0.8f );
		for ( var i = 0; i < 16; i++ ) GpuFx.Bubble( at + Rng.InSphere( 0.6f ), Rng.Float( 0.1f, 0.3f ), Rng.Float( 0f, 0.3f ), Rng.Float( 1f, 2f ) );
		Sfx.Play( "shield_break", at, 1.2f, 0.9f );
	}

	/// <summary> The tank on its back splits and burns: flames on it and burning oil dripping behind as it walks. </summary>
	void RuptureTank()
	{
		if ( tankBurning ) return;
		tankBurning = true;
		var tank = chest?.GetNodeOrNull<Node3D>( "Tank" );
		if ( tank is null ) return;
		var at = tank.GlobalPosition;
		AlienBlast.Spawn( GetTree().CurrentScene, at, 0.7f );
		Sfx.Play( "missile_boom", at, 1f, 0.7f );
		fires.Add( DiverFlame.On( tank, new Vector3( 0.4f, 1.8f, 0.9f ), 3f ) );
		fires.Add( DiverFlame.On( tank, new Vector3( -0.6f, -0.4f, 1.2f ), 2.2f ) );
		fires.Add( DiverFlame.On( chest, new Vector3( 2.2f, 2.6f, 1.6f ), 1.8f ) );
		GibKit.Chips( Gibs, at, Vector3.Back, Vector3.Forward, 0.3f, 3, 1.2f );
	}

	/// <summary> The belt jars smash; their glowing specimens tumble out. </summary>
	void SmashJars()
	{
		foreach ( var jar in body.FindChildren( "Jar", "", false, false ).OfType<MeshInstance3D>().Concat( body.FindChildren( "Jar Lid", "", false, false ).OfType<MeshInstance3D>() ).ToList() ) jar.Visible = false;
		foreach ( var s in body.FindChildren( "Specimen", "", false, false ).OfType<MeshInstance3D>().ToList() ) Fling( s, 3f );
		var at = body.ToGlobal( new Vector3( 0f, HipY + 0.6f, -2f ) );
		gore?.GooBurst( at, Vector3.Forward, new Color( 0.7f, 0.95f, 0.9f ), 20, 300f, 1f );
		Sfx.Play( "shield_break", at, 1.3f, 1.2f );
	}

	/// <summary> Each frame: holes spurt in beats and bubble, the fires burn and drop oil, a bleeding trail when low. </summary>
	void UpdateGore( float dt )
	{
		if ( sinceBeat >= 0.12f && holes.Count > 0 )
		{
			sinceBeat = 0f;
			holes.RemoveAll( h => !IsInstanceValid( h.At ) || h.Age > h.Life );
			foreach ( var h in holes )
			{
				var age = (float)h.Age;
				var beat = MathF.Max( 0f, MathF.Sin( age * 7f + h.Life ) );
				var outward = h.Gash ? h.At.GlobalBasis.Y.Normalized() : -h.At.GlobalBasis.Z.Normalized();
				var at = h.At.GlobalPosition + outward * 0.1f;
				var fade = h.Gash ? 1f : MathX.Clamp( 1f - age / h.Life, 0f, 1f );
				if ( beat > 0.4f ) gore?.GooBurst( at, outward * 2f + Vector3.Up * 0.2f, Goo, h.Gash ? 6 : 2, (h.Gash ? 520f : 380f) * (0.3f + beat) * (0.4f + 0.6f * fade), h.Gash ? 3.6f : 2.2f );
				if ( Rng.Float() < (h.Gash ? 0.8f : 0.35f) * fade ) GpuFx.Bubble( at + Rng.InSphere( 0.3f ), Rng.Float( 0.1f, 0.25f ), 0f, Rng.Float( 1f, 2f ) );
			}
		}
		// The burning tank drips oil that keeps burning on the sand behind it.
		if ( tankBurning && !IsDead && sinceFireDrop > 1.1f && chest?.GetNodeOrNull<Node3D>( "Tank" ) is { } tank )
		{
			sinceFireDrop = 0f;
			var at = tank.GlobalPosition;
			GreekFire.Light( GetTree().CurrentScene, at with { Y = ground + 0.5f }, 5f, 1.4f, Puppet ? 0f : 9f, this );
		}
		// Low on health it bleeds as it walks.
		if ( bleedingOut && !IsDead && sinceDrip > 0.35f )
		{
			sinceDrip = 0f;
			var from = ChestAt + Rng.InSphere( 2f ) with { Y = 0f } + Vector3.Down * 2f;
			gore?.GooDrip( from, Goo );
			if ( Rng.Float() < 0.4f && gore?.TraceWorld( from, from + Vector3.Down * 20f ) is { } floor ) gore.GooSplat( floor.Position + Rng.InSphere( 1f ).Flat(), floor.Normal, Rng.Float( 1.2f, 2.4f ), Goo );
		}
		// The lamp still crackles after it shorted.
		if ( lampOut && !IsDead && Rng.Float() < dt * 2f && lampNode is not null && IsInstanceValid( lampNode ) ) Sparks( lampNode.GlobalPosition, Vector3.Up, 4 );
	}

	/// <summary> Dead: the helmet blows off its shoulders, trailing goo and bubbles, and the fires flare. </summary>
	void BlowHelmet()
	{
		if ( helmet is null || !IsInstanceValid( helmet ) ) return;
		var at = helmet.GlobalTransform;
		var holder = new Node3D { Name = "Diver Helmet" };
		GetTree().CurrentScene.AddChild( holder );
		holder.GlobalPosition = at.Origin;
		helmet.Reparent( holder );
		foreach ( var p in helmet.FindChildren( "*", "StaticBody3D", true, false ).OfType<CreaturePart>().ToList() ) p.QueueFree();
		var g = Gib.Attach( holder, gore, 1.6f / U.In, 400f, 60f, (Forward * -0.4f + Vector3.Up + Rng.InSphere( 0.3f )).Normalized() * 11f, Goo );
		g.AngularVelocity = Rng.InSphere( 3f );
		var neck = chest.ToGlobal( new Vector3( 0f, 3.9f, 0f ) );
		var jet = new GooJet { Color = Goo, Lifetime = 3.5f, Strength = 2.2f };
		chest.AddChild( jet );
		jet.GlobalTransform = new Transform3D( UpAlong( Vector3.Up ) * new Basis( Vector3.Right, -MathF.PI / 2f ), neck );
		gore?.GooBurst( neck, Vector3.Up, Goo, 30, 520f, 2.6f );
		for ( var i = 0; i < 30; i++ ) GpuFx.Bubble( neck + Rng.InSphere( 1f ), Rng.Float( 0.12f, 0.35f ), Rng.Float( 0f, 0.5f ), Rng.Float( 1.2f, 2.4f ) );
		Sfx.Play( "missile_boom", neck, 1.4f, 0.6f );
		Sfx.Play( "shield_break", neck, 1.2f, 0.6f );
		foreach ( var f in fires ) if ( IsInstanceValid( f ) ) f.Flare();
	}
}

/// <summary>
/// Fire on the Deep Diver (the shorted lamp, the ruptured tank): flickering tongues of flame that lick upward (an alien green-
/// blue core inside orange), a warm light, smoke and bubbles rising off it. It burns underwater (it is that kind of sea).
/// </summary>
public partial class DiverFlame : Node3D
{
	readonly List<(MeshInstance3D Mesh, float Phase, float Height)> tongues = new();
	OmniLight3D light;
	float size, flare;
	TimeSince sinceSmoke;

	public static DiverFlame On( Node3D parent, Vector3 local, float size )
	{
		var f = new DiverFlame { Name = "Diver Flame", size = size };
		parent.AddChild( f );
		f.Position = local;
		StandardMaterial3D Fire( Color c, float energy ) => new()
		{
			AlbedoColor = c with { A = 0.7f }, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			BlendMode = BaseMaterial3D.BlendModeEnum.Add, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = energy, NoDepthTest = false, DisableFog = true,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		var outer = Fire( new Color( 1f, 0.32f, 0.05f ), 2.5f );
		var mid = Fire( new Color( 1f, 0.7f, 0.2f ), 3f );
		var core = Fire( new Color( 0.3f, 1f, 0.85f ), 2.5f );
		for ( var i = 0; i < 11; i++ )
		{
			var mat = i < 6 ? outer : i < 9 ? mid : core;
			var r = (i < 6 ? 0.32f : i < 9 ? 0.24f : 0.15f) * size;
			var mesh = SmoothKit.Ball( f, Rng.InSphere( 0.3f * size ).Flat(), new Vector3( r, r * 3.2f, r ), mat, null, "Tongue" );
			mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
			f.tongues.Add( (mesh, Rng.Float( 0f, 10f ), r * 3.2f) );
		}
		f.light = new OmniLight3D { LightColor = new Color( 1f, 0.6f, 0.25f ), LightEnergy = 1.1f * size, OmniRange = 3.5f * size, ShadowEnabled = false, Position = Vector3.Up * 0.6f * size };
		f.AddChild( f.light );
		Sfx.Play( "flambe", f.GlobalPosition, 0.9f, 0.8f );
		return f;
	}

	/// <summary> A big burst of flame (the diver dying). </summary>
	public void Flare() => flare = 1f;

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		var t = (float)Clock.Now;
		flare = MathF.Max( 0f, flare - dt * 0.8f );
		var big = 1f + flare * 1.5f;
		foreach ( var (mesh, phase, height) in tongues )
		{
			// Each tongue licks up, thins and drops back, out of step with the rest.
			var cycle = (t * 2.4f + phase) % 1f;
			var lick = MathF.Sin( cycle * MathF.PI );
			mesh.Scale = new Vector3( 1f - 0.4f * cycle, 0.6f + lick * 0.8f, 1f - 0.4f * cycle ) * big;
			mesh.Position = mesh.Position with { Y = height * 0.5f * (0.4f + cycle) * big };
		}
		light.LightEnergy = (1f + 0.3f * MathF.Sin( t * 17f ) + 0.2f * MathF.Sin( t * 7.3f )) * size * big;
		if ( sinceSmoke > 0.12f )
		{
			sinceSmoke = 0f;
			var top = GlobalPosition + Vector3.Up * size * 1.6f * big;
			GpuFx.SandPuff( top, Vector3.Up * 1.5f + Rng.InSphere( 0.4f ), new Color( 0.12f, 0.12f, 0.13f ), Rng.Float( 18f, 30f ) * size, Rng.Float( 1.6f, 2.6f ) );
			for ( var e = 0; e < 2; e++ ) GooDroplet.Spawn( GlobalPosition + Rng.InSphere( 0.3f * size ) + Vector3.Up * 0.5f * size, Vector3.Up * Rng.Float( 1.5f, 3.5f ) + Rng.InSphere( 0.8f ), e == 0 ? new Color( 1f, 0.75f, 0.3f ) : new Color( 1f, 0.4f, 0.1f ), Rng.Float( 0.25f, 0.45f ), 0.6f );
			if ( Rng.Float() < 0.6f ) GpuFx.Bubble( top + Rng.InSphere( 0.3f ), Rng.Float( 0.05f, 0.14f ), 0f, Rng.Float( 0.8f, 1.6f ) );
		}
	}
}
