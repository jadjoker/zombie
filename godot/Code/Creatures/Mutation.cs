using Godot;

/// <summary>
/// A mob that swam through alien goo (<see cref="GooPuddle"/>, issue #59): it glows (a pulsing neon green rim over its
/// look and a green light), grows <see cref="Grow"/> times, takes <see cref="Armour"/> of every hit (shots in
/// NetCreatures.Intercept, blasts in PlayerPerks.Hurt) and moves <see cref="SpeedUp"/> times as fast (its own step each
/// frame, stretched). Bosses, scenery and the heavy elites never mutate. Online the host mutates; joiners' puppets get
/// the look from the snapshot flag.
/// </summary>
public partial class Mutation : Node
{
	public const float Grow = 1.3f, SpeedUp = 1.3f, Armour = 0.6f;
	/// <summary> Seconds the growth takes. </summary>
	public const float GrowTime = 0.7f;
	/// <summary> Tests: how many mutated. </summary>
	public static int Count;

	const string Code = @"shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back;
uniform vec4 tint : source_color = vec4( 0.45, 1.0, 0.3, 1.0 );
void fragment()
{
	float rim = pow( 1.0 - clamp( dot( NORMAL, VIEW ), 0.0, 1.0 ), 1.6 );
	float pulse = 0.65 + 0.35 * sin( TIME * 5.0 );
	ALBEDO = tint.rgb * ( 0.1 + rim * 2.2 ) * pulse;
}";
	static readonly Shader GlowShader = ShaderPrep.Shared( Code );
	static ShaderMaterial overlay;

	/// <summary> Which mobs it can happen to: enemies, not bosses, scenery, swarms or the heavy elites. </summary>
	public static bool Can( Creature c ) => c is not null && c.IsEnemy && !c.IsDead && !c.Mutated && HookFx.WhipThrowable( c )
		&& c is not (MimicOctopus or HomingMissile or FishSwarm or GardenEel);

	/// <summary> It mutates (no-op if it can't or already has). </summary>
	public static bool Apply( Creature c )
	{
		if ( !Can( c ) ) return false;
		c.Mutated = true;
		Count++;
		c.AddChild( new Mutation { Name = "Mutation" } );
		return true;
	}

	/// <summary> A node it grows: its scale is kept at `grow` times what the mob gives it (tracked, so a mob that sets its
	/// own scale each frame keeps doing so). </summary>
	sealed class Grown { public Node3D Node; public Vector3 LastSet, LastBase; }

	Creature creature;
	float grow = 1f;
	Vector3 last;
	bool hasLast;
	/// <summary> The mob, and its parts that live outside it (the Bloober's and Squilien's segments sit in the scene). </summary>
	readonly List<Grown> grown = new();

	public override void _Ready()
	{
		creature = GetParent<Creature>();
		overlay ??= new ShaderMaterial { Shader = GlowShader };
		grown.Add( new Grown { Node = creature, LastSet = creature.Scale, LastBase = creature.Scale } );
		Paint();
		var light = new OmniLight3D { Name = "Mutant Glow", LightColor = new Color( 0.45f, 1f, 0.35f ), LightEnergy = 0.8f, OmniRange = 3.5f, ShadowEnabled = false };
		creature.AddChild( light );
		light.Position = Vector3.Up * 0.6f;
		var at = creature.GlobalPosition + Vector3.Up * 0.6f;
		if ( creature.GetTree().CurrentScene is { } scene ) AlienBlast.Spawn( scene, at, 0.7f );
		Sfx.Play( "mutate", at, 0.9f, Rng.Float( 0.9f, 1.1f ) );
	}

	/// <summary>
	/// The glow over every mesh of its look, its outside parts found (again a few times: a mob just spawned builds its
	/// look a frame later).
	/// </summary>
	void Paint()
	{
		PaintUnder( creature );
		foreach ( var part in CreaturePart.All )
		{
			if ( part.Creature != creature || !IsInstanceValid( part ) || creature.IsAncestorOf( part ) ) continue;
			PaintUnder( part );
			if ( !grown.Any( g => g.Node == part ) ) grown.Add( new Grown { Node = part, LastSet = part.Scale, LastBase = part.Scale } );
		}
	}

	static void PaintUnder( Node root )
	{
		foreach ( var node in root.FindChildren( "*", "", true, false ) )
			if ( node is MeshInstance3D mesh && mesh.MaterialOverlay is null ) mesh.MaterialOverlay = overlay;
	}

	/// <summary> Tests: how many meshes glow, its own and its outside parts'. </summary>
	public int Glowing => grown.Sum( g => IsInstanceValid( g.Node ) ? g.Node.FindChildren( "*", "", true, false ).Count( n => n is MeshInstance3D { MaterialOverlay: not null } ) : 0 );
	/// <summary> Tests: how much bigger it is than it makes itself. </summary>
	public float Size => grown.Count > 0 && IsInstanceValid( grown[0].Node ) ? grown[0].Node.Scale.X / grown[0].LastBase.X : 1f;

	float age;
	int painted;
	static readonly float[] Repaint = { 0.1f, 0.5f, 1.5f };

	public override void _Process( double delta )
	{
		if ( creature is null || !IsInstanceValid( creature ) || creature.IsDead ) return;
		var dt = (float)delta;
		age += dt;
		if ( painted < Repaint.Length && age >= Repaint[painted] ) { painted++; Paint(); }
		// Grows: on top of whatever scale it gives itself.
		grow = MathF.Min( Grow, grow + (Grow - 1f) * dt / GrowTime );
		for ( var i = grown.Count - 1; i >= 0; i-- )
		{
			var g = grown[i];
			if ( !IsInstanceValid( g.Node ) ) { grown.RemoveAt( i ); continue; }
			var s = g.Node.Scale;
			var baseScale = s.IsEqualApprox( g.LastSet ) ? g.LastBase : s;
			g.Node.Scale = baseScale * grow;
			g.LastSet = g.Node.Scale;
			g.LastBase = baseScale;
		}

		// Faster: its own step this frame, stretched (it runs after its creature). Not for puppets (the host moves them),
		// nor while stunned, carried or frozen, nor for a jump (a teleport or a big shove).
		var pos = creature.GlobalPosition;
		if ( hasLast && !creature.Puppet && !creature.BrainOff )
		{
			var step = pos - last;
			if ( creature.PathsOnNav ) step.Y = 0f;
			var length = step.Length();
			if ( length > 0.0005f && length < 1.5f )
			{
				var next = pos + step * (SpeedUp - 1f);
				if ( !creature.PathsOnNav ) next = Sculpt.InBounds( next );
				creature.GlobalPosition = next;
				pos = next;
			}
		}
		last = pos;
		hasLast = true;
	}
}
