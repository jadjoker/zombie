using Godot;

/// <summary>
/// Loads the Blender-made first-person models (gun, arms and hands in one rig) the s&box game used, straight from
/// their FBX files: the base model plus one FBX per animation (name@anim.fbx), merged into one AnimationPlayer the
/// way the s&box .vmdl listed them. Also places the model the way s&box saw it.
/// </summary>
public static class WeaponModels
{
	/// <summary> Animations per model, with whether they loop (from the .vmdl files). </summary>
	static readonly Dictionary<string, (string Name, bool Loop)[]> animations = new()
	{
		["rifle"] = new[] { ("idle", true), ("fire", false), ("draw", false), ("reload", false), ("sprint", true) },
		["shotgun"] = new[] { ("idle", true), ("fire", false), ("draw", false), ("sprint", true), ("reload_start", false), ("reload_shell", false), ("reload_hold", true), ("reload_end", false) },
		["axe"] = new[] { ("swing_r", false), ("swing_l", false) },
	};

	/// <summary> Muzzle attachments from the .vmdl: bone and offset in the bone's space (inches). </summary>
	static readonly Dictionary<string, (string Bone, Vector3 Offset)> muzzles = new()
	{
		["rifle"] = ("gun", new Vector3( 0f, 36.2f, 3f )),
		["shotgun"] = ("gun", new Vector3( 0f, 40f, 5.2f )),
	};

	static readonly Dictionary<string, AnimationLibrary> libraries = new();

	/// <summary>
	/// A new instance of a weapon model under a holder node. The holder's space is s&box model space: the FBX was
	/// exported at 0.01 per inch with s&box forward, so it's scaled to metres and turned to face Godot's -Z.
	/// </summary>
	public static (Node3D Root, AnimationPlayer Player, Skeleton3D Skeleton) Create( string name )
	{
		// The trident shooter has no file of its own: it is the Blaster's rig with its own gun (TridentModel).
		var trident = name is "trident" or "gorevac" or "bubble" or "spear" or "harpoongun" or "lure" or "spines" or "seeds"
			or "goo" or "golem" or "arclance" or "capmine" or "fryer" or "mallet" or "pinball" or "flippers" or "octogun" or "anchor" or "rocket";   // the spear too   // the Gore Vac and Bubble Cannon borrow the same rig
		var file = trident ? TridentModel.Rig : name;
		var scene = GD.Load<PackedScene>( $"res://assets/models/weapons/{file}/{file}.fbx" );
		var model = scene.Instantiate<Node3D>();
		model.Name = "Model";
		model.Scale = Vector3.One * 2.54f;                 // 0.01 m per exported inch -> 0.0254 m per inch
		model.RotationDegrees = new Vector3( 0f, 180f, 0f ); // the FBX comes in with s&box forward on +X after the rig turn; face Godot -Z

		var holder = new Node3D { Name = name };
		holder.AddChild( model );

		var skeleton = model.FindChildren( "*", "Skeleton3D", true, false ).OfType<Skeleton3D>().FirstOrDefault();
		if ( trident )
		{
			TridentModel.StripGun( model );
			if ( skeleton is not null && name == "gorevac" ) GoreVacModel.Attach( skeleton );   // brings its own Muzzle node
			else if ( skeleton is not null && name == "bubble" ) BubbleCannonModel.Attach( skeleton );
			else if ( skeleton is not null && name == "spear" ) SpearModel.Attach( skeleton );
			else if ( skeleton is not null && name == "harpoongun" ) HarpoonModel.Attach( skeleton );
			else if ( skeleton is not null && name == "lure" ) GunKit.Attach( skeleton, "Lantern Lure", HookModels.LureLauncher, HookModels.LureMuzzle );
			else if ( skeleton is not null && name == "spines" ) GunKit.Attach( skeleton, "Spine Gun", CoralModels.SpineGun, CoralModels.SpineMuzzle );
			else if ( skeleton is not null && name == "seeds" ) GunKit.Attach( skeleton, "Reef Seeds", CoralModels.SeedPod, CoralModels.SeedMuzzle );
			else if ( skeleton is not null && name == "goo" ) GunKit.Attach( skeleton, "Goo Gun", GooModels.GooGun, GooModels.GooMuzzle );
			else if ( skeleton is not null && name == "golem" ) GunKit.Attach( skeleton, "Golem Launcher", GooModels.GolemLauncher, GooModels.GolemMuzzle );
			else if ( skeleton is not null && name == "arclance" ) GunKit.Attach( skeleton, "Arc Lance", EelModels.Lance, EelModels.LanceMuzzle );
			else if ( skeleton is not null && name == "capmine" ) GunKit.Attach( skeleton, "Capacitor Mine", EelModels.MineLauncher, EelModels.MineMuzzle );
			else if ( skeleton is not null && name == "fryer" ) GunKit.Attach( skeleton, "Fish Fryer", ChefModels.Fryer, ChefModels.FryerMuzzle );
			else if ( skeleton is not null && name == "mallet" )
			{
				GunKit.Attach( skeleton, "Meat Tenderiser", ChefModels.MalletHead, ChefModels.MalletMuzzle );
				skeleton.AddChild( new OneHandGrip { Name = "One Hand Grip" } );
			}
			else if ( skeleton is not null && name == "pinball" ) GunKit.Attach( skeleton, "Pinball Launcher", PinballModels.Launcher, PinballModels.LauncherMuzzle );
			else if ( skeleton is not null && name == "flippers" ) GunKit.Attach( skeleton, "Flipper Arms", PinballModels.Flippers, PinballModels.FlipperMuzzle );
			else if ( skeleton is not null && name == "octogun" ) GunKit.Attach( skeleton, "Octopus Gun", KrakenModels.OctopusGun, KrakenModels.GunMuzzle );
			else if ( skeleton is not null && name == "anchor" ) GunKit.Attach( skeleton, "Anchor Flail", KrakenModels.AnchorFlail, KrakenModels.AnchorMuzzle );
			else if ( skeleton is not null && name == "rocket" ) GunKit.Attach( skeleton, "Rocket Launcher", RocketModels.Launcher, RocketModels.Muzzle );
			else if ( skeleton is not null ) TridentModel.Attach( skeleton );
		}
		var player = new AnimationPlayer { Name = "AnimationPlayer" };
		model.AddChild( player );
		player.RootNode = player.GetPathTo( model );
		player.AddAnimationLibrary( "", Library( file ) );

		foreach ( var mesh in model.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() )
			mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

		var muzzle = RifleModels.ByModel( name ) is { } design ? ("gun", design.Muzzle) : muzzles.GetValueOrDefault( name );
		if ( skeleton is not null && muzzle.Item1 is not null )
		{
			var attach = new BoneAttachment3D { Name = "MuzzleBone", BoneName = muzzle.Item1 };
			skeleton.AddChild( attach );
			attach.AddChild( new Node3D { Name = "Muzzle", Position = muzzle.Item2 * 0.01f } );
		}
		return (holder, player, skeleton);
	}

	public static Node3D Muzzle( Node3D root ) => root.FindChild( "Muzzle", true, false ) as Node3D;

	static AnimationLibrary Library( string name )
	{
		if ( libraries.TryGetValue( name, out var cached ) ) return cached;
		var library = new AnimationLibrary();
		var set = RifleModels.ByModel( name ) is not null ? "rifle" : name;   // every rifle design has the rifle's animations
		foreach ( var (anim, loop) in animations.GetValueOrDefault( set, Array.Empty<(string, bool)>() ) )
		{
			var path = $"res://assets/models/weapons/{name}/{name}@{anim}.fbx";
			if ( !ResourceLoader.Exists( path ) ) continue;
			var source = GD.Load<PackedScene>( path ).Instantiate();
			var sourcePlayer = source.FindChildren( "*", "AnimationPlayer", true, false ).OfType<AnimationPlayer>().FirstOrDefault();
			var list = sourcePlayer?.GetAnimationList();
			if ( list is { Length: > 0 } )
			{
				var clip = (Animation)sourcePlayer.GetAnimation( list[0] ).Duplicate();
				clip.LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
				library.AddAnimation( anim, clip );
			}
			source.Free();
		}
		libraries[name] = library;
		return library;
	}
}
