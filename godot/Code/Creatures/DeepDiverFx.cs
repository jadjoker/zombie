using Godot;

/// <summary>
/// The Deep Diver's specimen jar: lobbed in an arc from its hand to a ring on the sand; it shatters on landing, and a player
/// within <see cref="DeepDiver.JarRadius"/> is caught in a fresh jar that seals round them: held (Scripted) with the air running
/// out (<see cref="DeepDiver.JarDps"/>), until they mash jump <see cref="DeepDiver.JarMashes"/> times, a teammate shoots it
/// open (<see cref="DeepDiver.JarHealth"/>, a hit sphere on the diver's <see cref="DeepDiver.JarIndex"/>), or
/// <see cref="DeepDiver.JarTime"/> runs out and it bursts. The host (or offline) traps; joiners get a copy round whoever the
/// host says is held (<see cref="ShowHeld"/>).
/// </summary>
public partial class SpecimenJar : Node3D
{
	public static readonly List<SpecimenJar> All = new();
	public DeepDiver Diver { get; private set; }
	public PlayerSurvivor Held { get; private set; }
	/// <summary> The jar holding this machine's player, if any (the HUD's mash prompt). </summary>
	public static SpecimenJar LocalHeld => All.FirstOrDefault( j => j.Held is not null && j.Held == PlayerSurvivor.Local );
	public int Mashes { get; private set; }
	public int MashesNeeded => Diver is not null && IsInstanceValid( Diver ) ? Diver.JarMashes : 8;

	Vector3 from, to;
	float flight, age, hp, tick;
	bool real, landed, copy;
	Node3D look;
	CreaturePart part;

	public override void _EnterTree() => All.Add( this );
	public override void _ExitTree() { All.Remove( this ); if ( Held?.Controller is { } c && IsInstanceValid( c ) && !copy ) c.Scripted = false; }

	public static SpecimenJar Throw( DeepDiver owner, Vector3 from, Vector3 to, float flight, bool real )
	{
		var j = new SpecimenJar { Name = "Specimen Jar", Diver = owner, from = from, to = to, flight = flight, real = real };
		owner.GetTree().CurrentScene.AddChild( j );
		j.GlobalPosition = from;
		j.Build( 0.6f );
		return j;
	}

	void Build( float size )
	{
		look?.QueueFree();
		look = new Node3D { Name = "Look" };
		AddChild( look );
		var glass = Sculpt.Membrane( new Color( 0.7f, 0.95f, 0.9f ), 0.3f );
		glass.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
		var brass = Sculpt.Paint( new Color( 0.8f, 0.58f, 0.24f ), 0.32f, 0.85f );
		Sculpt.Limb( look, Vector3.Zero, Vector3.Up * size * 2.4f, size, size, glass, "Glass" );
		Sculpt.Limb( look, Vector3.Up * size * 2.4f, Vector3.Up * size * 2.65f, size * 1.08f, size * 1.08f, brass, "Lid" );
		Sculpt.Limb( look, Vector3.Down * 0.02f, Vector3.Up * size * 0.12f, size * 1.05f, size * 1.05f, brass, "Base" );
	}

	public override void _Process( double delta )
	{
		var dt = (float)delta;
		age += dt;
		if ( !landed )
		{
			var k = MathF.Min( 1f, age / flight );
			GlobalPosition = from.Lerp( to, k ) + Vector3.Up * MathF.Sin( k * MathF.PI ) * (from.DistanceTo( to ) * 0.35f);
			look.Rotation = new Vector3( age * 6f, age * 2f, 0f );
			if ( k >= 1f ) Land();
			return;
		}
		if ( Held is null ) { if ( age > 0.5f ) QueueFree(); return; }
		if ( Held.Controller is not { } c || !IsInstanceValid( c ) || !Held.IsAlive ) { Smash( false ); return; }
		GlobalPosition = c.GlobalPosition;
		look.Rotation = Vector3.Zero;
		if ( copy ) return;
		c.Scripted = true;
		c.Velocity = Vector3.Zero;
		// Mash jump to crack it.
		if ( c.In.JustPressed( "jump" ) )
		{
			Mashes++;
			Sfx.Play( "shield_block", GlobalPosition + Vector3.Up, 0.5f, 1f + Mashes * 0.04f );
			look.Scale = Vector3.One * 1.05f;
			if ( Mashes >= MashesNeeded ) { Smash( true ); return; }
		}
		look.Scale = look.Scale.Lerp( Vector3.One, 1f - MathF.Exp( -12f * dt ) );
		// The air runs out.
		if ( (tick -= dt) <= 0f )
		{
			tick = 0.5f;
			Held.Health?.OnDamage( new DamageInfo { Damage = (Diver?.JarDps ?? 5f) * 0.5f, Attacker = Diver, Position = c.GlobalPosition + Vector3.Up, Origin = c.GlobalPosition } );
		}
		if ( age >= (Diver?.JarTime ?? 6f) ) { Held.Health?.OnDamage( new DamageInfo { Damage = Diver?.JarBreakDamage ?? 15f, Attacker = Diver, Position = c.GlobalPosition + Vector3.Up, Origin = c.GlobalPosition } ); Smash( true ); }
	}

	void Land()
	{
		landed = true;
		age = 0f;
		Sfx.Play( "shield_break", GlobalPosition, 1f, 1.3f );
		GoreSystem.Get()?.GooBurst( GlobalPosition + Vector3.Up * 0.3f, Vector3.Up, new Color( 0.7f, 0.95f, 0.9f ), 10, 220f, 0.6f );
		look.Visible = false;
		if ( !real || Diver is null || !IsInstanceValid( Diver ) ) return;
		var radius = Diver.JarRadius;
		var prey = PlayerSurvivor.All.Where( p => p.IsAlive && p.Controller is { Scripted: false } && p.RealPosition.DistanceTo( GlobalPosition ) < radius && !All.Any( j => j.Held == p ) )
			.OrderBy( p => p.RealPosition.DistanceTo( GlobalPosition ) ).FirstOrDefault();
		if ( prey is not null ) Diver.Catch( prey, this );
	}

	/// <summary> Seals a fresh jar round a player. </summary>
	public void Trap( PlayerSurvivor p )
	{
		Held = p;
		age = 0f;
		hp = Diver?.JarHealth ?? 160f;
		Build( 1.05f );
		look.Visible = true;
		look.Scale = new Vector3( 1.3f, 0.2f, 1.3f );
		var t = look.CreateTween();
		t.TweenProperty( look, "scale", Vector3.One, 0.25f ).SetEase( Tween.EaseType.Out ).SetTrans( Tween.TransitionType.Back );
		Sfx.Play( "octo_grab", GlobalPosition, 0.9f, 1.3f );
		if ( copy ) return;
		part = CreaturePart.Create( Diver, DeepDiver.JarIndex, "Specimen Jar Glass", 1.3f );
		AddChild( part );
		part.Position = Vector3.Up * 1.2f;
		if ( p.Controller is { } c ) { c.Scripted = true; c.Velocity = Vector3.Zero; }
		if ( AutoTest.Requested ) GD.Print( $"[autotest] diver: {p.Controller?.Name} is in a jar" );
	}

	/// <summary> A teammate's shot on the glass. </summary>
	public void Hurt( float damage )
	{
		hp -= damage;
		look.Scale = Vector3.One * 1.04f;
		if ( hp <= 0f ) Smash( true );
	}

	/// <summary> The glass gives: the player is let out. </summary>
	public void Smash( bool counted )
	{
		if ( IsQueuedForDeletion() ) return;
		if ( counted ) DeepDiver.JarsBroken++;
		if ( Held?.Controller is { } c && IsInstanceValid( c ) && !copy ) { c.Scripted = false; NetPlayer.Push( c, Vector3.Up * 3f ); }
		Sfx.Play( "shield_break", GlobalPosition + Vector3.Up, 1f, 1.1f );
		GoreSystem.Get()?.GooBurst( GlobalPosition + Vector3.Up, Vector3.Up, new Color( 0.7f, 0.95f, 0.9f ), 14, 260f, 0.8f );
		Held = null;
		QueueFree();
	}

	/// <summary> A joiner: glass round each player the host says is held, none round the rest. </summary>
	public static void ShowHeld( DeepDiver owner, List<long> peers )
	{
		foreach ( var j in All.Where( j => j.copy && j.Diver == owner ).ToList() )
		{
			var id = j.Held?.Controller is { } c ? (c.IsRemote ? c.PeerId : Net.Me) : -1;
			if ( !peers.Contains( id ) ) j.QueueFree();
		}
		foreach ( var peer in peers )
		{
			var who = PlayerSurvivor.All.FirstOrDefault( p => p.Controller is { } c && (c.IsRemote ? c.PeerId : Net.Me) == peer );
			if ( who is null || All.Any( j => j.Held == who ) ) continue;
			var j = new SpecimenJar { Name = "Specimen Jar", Diver = owner, copy = true, landed = true };
			owner.GetTree().CurrentScene.AddChild( j );
			j.GlobalPosition = who.RealPosition;
			j.Trap( who );
		}
	}
}
