using Godot;

/// <summary>
/// --netrobots: online co-op with the joiner on Hook-Bot, then Pinball-Bot, Eel-Bot, Chef-Bot, Kraken-Bot and Captain-Bot. Run one copy with `--host` and one with
/// `--join 127.0.0.1 --class hookbot`. The host puts a crab in front of the joiner's robot for each step; the joiner
/// presses the real buttons (so they go over the wire), and both check what came of it: the harpoon reels the host's
/// crab in, the cutlass, lure, grapple kick, pinball, bumper and roll hurt it on the host, and the joiner's puppet
/// shows it. Then the bosses go for the joiner (the Cave Warden hears its shots, Davey sinks it).
/// </summary>
public partial class AutoTest
{
	static readonly string[] RobotSteps = { "harpoon", "cutlass", "lure", "grapple", "pinball", "bumper", "roll", "arc", "ride", "fryer", "mallet", "grip", "erupt", "siphon", "chainshot", "anchor", "dropanchor" };

	async Task NetRobotsTest()
	{
		DockHouse.Current?.SkipDive();
		await WaitForNav();
		var host = Net.IsHost;
		GD.Print( $"[autotest] netrobots: {(host ? "hosting" : "joining")}" );
		PlayerController other = null;
		for ( var t = 0f; t < 40f && other is null; t += 0.25f )
		{
			await Wait( 0.25f );
			foreach ( var id in Net.Peers ) other = Net.RemoteOf( id ) ?? other;
		}
		Check( other is not null, "the other player's robot never showed up" );
		if ( other is null ) { Finish(); return; }
		DevFlags.FreezeEnemies = true;
		player.GetNode<PlayerSurvivor>( "PlayerSurvivor" ).Health.Invulnerable = true;
		if ( host ) await RobotsHost( other ); else await RobotsJoin( other );
		await NetBossesOnRobots( host, other );
		Finish();
	}

	// ---- The host: a crab for each step, and what came of it ----

	async Task RobotsHost( PlayerController other )
	{
		// Out of the way, so the crabs never go for this robot.
		await Wait( 4f );
		player.GlobalPosition = Nav.Closest( player, other.GlobalPosition + new Vector3( 25f, 0f, 25f ) ) + Vector3.Up * 0.1f;
		foreach ( var step in RobotSteps )
		{
			if ( !IsInstanceValid( other ) ) return;
			if ( step == "pinball" )
				for ( var t = 0f; t < 15f && other.Robot != RobotClass.PinballBot; t += 0.25f ) await Wait( 0.25f );
			if ( step == "arc" )
				for ( var t = 0f; t < 15f && other.Robot != RobotClass.EelBot; t += 0.25f ) await Wait( 0.25f );
			if ( step == "fryer" )
				for ( var t = 0f; t < 15f && other.Robot != RobotClass.ChefBot; t += 0.25f ) await Wait( 0.25f );
			if ( step == "grip" )
				for ( var t = 0f; t < 15f && other.Robot != RobotClass.KrakenBot; t += 0.25f ) await Wait( 0.25f );
			if ( step == "chainshot" )
				for ( var t = 0f; t < 15f && other.Robot != RobotClass.CaptainBot; t += 0.25f ) await Wait( 0.25f );
			var forward = new Angles( 0f, other.EyeAngles.Yaw, 0f ).Forward.Flat().SafeNormal();
			var gap = step switch { "cutlass" or "mallet" or "grip" or "anchor" or "dropanchor" => 1.9f, "erupt" or "siphon" => 6f, "bumper" => 4.5f, "fryer" => 3.5f, "grapple" => 11f, "lure" => 9f, "roll" => 6f, _ => 7f };
			var at = Nav.Closest( player, other.GlobalPosition + forward * gap ) + Vector3.Up * 0.3f;
			var crab = WaveDirector.Current.SpawnAt( WaveDirector.EnemyKind.Crab, at, other.GlobalPosition ) as Creature;
			if ( crab is null ) { Check( false, $"{step}: no crab" ); continue; }
			crab.Health.MaxHealth = crab.Health.Current = 600f;
			var hp = crab.Health.Current;
			var startGap = crab.GlobalPosition.DistanceTo( other.GlobalPosition );
			int reels = HookFx.Reels, launched = PinballFx.Launched, kraken = KrakenFx.Launched;
			bool grabbed = false, decoy = false;
			var nearest = startGap;
			var farthest = startGap;
			for ( var t = 0f; t < 9f; t += 0.05f )
			{
				await Wait( 0.05f );
				if ( !IsInstanceValid( crab ) || crab.IsDead || !IsInstanceValid( other ) ) break;
				grabbed |= crab.Grabbed;
				decoy |= other.GetNodeOrNull<PlayerSurvivor>( "PlayerSurvivor" )?.Decoy is LanternLure;
				var d = crab.GlobalPosition.DistanceTo( other.GlobalPosition );
				nearest = MathF.Min( nearest, d );
				farthest = MathF.Max( farthest, d );
			}
			var lost = hp - (IsInstanceValid( crab ) && !crab.IsDead ? crab.Health.Current : 0f);
			GD.Print( $"[autotest] netrobots: host {step}: crab {crab.NetId} lost {lost:0}, gap {startGap:0.0} m, nearest {nearest:0.0}, farthest {farthest:0.0}, grabbed {grabbed}, reels {HookFx.Reels - reels}, launched {PinballFx.Launched - launched}, decoy {decoy}; harpoons {HookFx.Harpoons} hits {HookFx.HarpoonHits} lodged {HookFx.Lodged}, bumper pops {PinballFx.Pops}" );
			switch ( step )
			{
				case "harpoon":
					Check( grabbed && HookFx.Reels > reels, "the joiner's harpoon never hooked the host's crab" );
					Check( startGap - nearest > 2.5f, "the joiner's harpoon didn't reel the host's crab in" );
					break;
				case "lure":
					Check( decoy, "the joiner's lantern lure was never the decoy on the host" );
					Check( lost > 1f, "the joiner's lure burst didn't hurt the host's crab" );
					break;
				case "bumper":
					Check( PinballFx.Launched > launched, "the joiner's bumper didn't launch the host's crab" );
					Check( farthest - startGap > 1.5f, "the joiner's bumper didn't send the host's crab flying" );
					Check( lost > 1f, "the joiner's bumper didn't hurt the host's crab" );
					// The host runs its own copy of the joiner's bumper: clear it so it can't pop the roll's crab.
					foreach ( var b in PopBumper.Of( other ) ) b.Break();
					break;
				case "grip" or "erupt" or "siphon" or "dropanchor":
					Check( lost > 1f, $"the joiner's {step} didn't hurt the host's crab" );
					Check( KrakenFx.Launched > kraken, $"the joiner's {step} didn't send the host's crab flying" );
					break;
				default:
					Check( lost > 1f, $"the joiner's {step} didn't hurt the host's crab" );
					break;
			}
			if ( IsInstanceValid( crab ) ) crab.QueueFree();
			await Wait( 2f );
		}
	}

	// ---- The joiner: wait for each crab, press the buttons ----

	async Task RobotsJoin( PlayerController other )
	{
		var (spot, yaw) = OpenLane( 14f );
		void Home()
		{
			player.GlobalPosition = spot + Vector3.Up * 0.1f;
			player.Velocity = Vector3.Zero;
			player.EyeAngles = new Angles( 0f, yaw, 0f );
		}
		Home();
		var inventory = player.GetNode<WeaponInventory>( "WeaponInventory" );
		var lastId = 0;
		async Task Press( string action, float hold = 0.06f )
		{
			Input.ActionPress( action );
			await Wait( hold );
			Input.ActionRelease( action );
		}
		void Aim( Creature c ) => AimAt( SkillFx.NearestPart( c, c.GlobalPosition + Vector3.Up * 0.5f ) );
		foreach ( var step in RobotSteps )
		{
			if ( step == "pinball" ) { RobotClass.Pick( RobotClass.PinballBot, player ); inventory = player.GetNode<WeaponInventory>( "WeaponInventory" ); }
			if ( step == "arc" ) { RobotClass.Pick( RobotClass.EelBot, player ); inventory = player.GetNode<WeaponInventory>( "WeaponInventory" ); }
			if ( step == "fryer" ) { RobotClass.Pick( RobotClass.ChefBot, player ); inventory = player.GetNode<WeaponInventory>( "WeaponInventory" ); }
			if ( step == "grip" ) { RobotClass.Pick( RobotClass.KrakenBot, player ); inventory = player.GetNode<WeaponInventory>( "WeaponInventory" ); }
			if ( step == "chainshot" ) { RobotClass.Pick( RobotClass.CaptainBot, player ); inventory = player.GetNode<WeaponInventory>( "WeaponInventory" ); }
			Home();
			// Each step's weapon in hand before the crab comes.
			var pick = step switch
			{
				"harpoon" or "cutlass" => inventory.Weapons.FirstOrDefault( w => w.HarpoonGun ),
				"lure" => inventory.Weapons.FirstOrDefault( w => w.Lure ),
				"pinball" => inventory.Weapons.FirstOrDefault( w => w.Pinball ),
				"bumper" => inventory.Weapons.FirstOrDefault( w => w.Bumpers ),
				"arc" or "ride" => inventory.Weapons.FirstOrDefault( w => w.Lance ),
				"fryer" => inventory.Weapons.FirstOrDefault( w => w.Fryer ),
				"mallet" => inventory.Weapons.FirstOrDefault( w => w.Mallet ),
				"grip" or "erupt" => inventory.Weapons.FirstOrDefault( w => w.OctoGun ),
				"siphon" => inventory.Weapons.FirstOrDefault( w => w.Siphon ),
				"chainshot" or "dropanchor" => inventory.Weapons.FirstOrDefault( w => w.ChainGun ),
				"anchor" => inventory.Weapons.FirstOrDefault( w => w.Anchor ),
				_ => null,
			};
			if ( pick is not null ) inventory.Select( pick, force: true );
			Creature crab = null;
			for ( var t = 0f; t < 25f && crab is null; t += 0.1f )
			{
				await Wait( 0.1f );
				crab = Creature.Everyone.FirstOrDefault( c => c.Puppet && c is JunkCrab && !c.IsDead && c.NetId > lastId );
			}
			Check( crab is not null, $"{step}: the host's crab never came" );
			if ( crab is null ) return;
			lastId = crab.NetId;
			await Wait( 0.6f );   // placed from a few snapshots
			var hp = crab.Health.Current;
			var gap = crab.GlobalPosition.DistanceTo( player.GlobalPosition );
			var nearest = gap;
			var farthest = gap;
			Aim( crab );
			await Wait( 0.15f );
			Aim( crab );
			switch ( step )
			{
				case "harpoon": await Press( "attack2" ); break;
				case "cutlass":
					for ( var i = 0; i < 3; i++ ) { Aim( crab ); await Press( "attack1" ); await Wait( 0.35f ); }
					break;
				case "lure":
					AimAt( crab.GlobalPosition + (player.GlobalPosition - crab.GlobalPosition).Flat().SafeNormal() * 1.5f );
					await Press( "attack1" );
					await Wait( 2.5f );
					await Press( "attack2" );
					break;
				case "grapple": await Press( "surge" ); break;
				case "pinball": await Press( "attack1", 0.7f ); break;
				case "bumper": await Press( "attack1", 0.3f ); break;
				case "arc":
					Input.ActionPress( "attack1" );
					for ( var t = 0f; t < 1.5f; t += 0.1f ) { Aim( crab ); await Wait( 0.1f ); }
					Input.ActionRelease( "attack1" );
					await Wait( 0.1f );
					await Press( "attack2" );
					break;
				case "ride": await Press( "surge" ); break;
				case "fryer":
					Input.ActionPress( "attack1" );
					for ( var t = 0f; t < 1.5f; t += 0.1f ) { Aim( crab ); await Wait( 0.1f ); }
					Input.ActionRelease( "attack1" );
					break;
				case "mallet":
					for ( var i = 0; i < 2; i++ ) { Aim( crab ); await Press( "attack1" ); await Wait( 1f ); }
					break;
				case "grip": await Press( "attack1", 0.6f ); break;
				case "erupt":
					AimAt( crab.GlobalPosition );
					await Wait( 0.1f );
					await Press( "attack2" );
					break;
				case "anchor": await Press( "attack1" ); break;
				case "siphon":
					for ( var i = 0; i < 3; i++ ) { Aim( crab ); await Press( "attack1" ); await Wait( 0.4f ); }
					await Wait( 1.5f );
					await Press( "attack2" );
					break;
				case "chainshot": await Press( "attack1", 0.1f ); break;
				case "dropanchor": await Press( "surge" ); break;
				case "roll":
					await Press( "surge" );
					Input.ActionPress( "forward" );
					for ( var t = 0f; t < 2.5f; t += 0.1f ) { player.EyeAngles = new Angles( 0f, yaw, 0f ); await Wait( 0.1f ); }
					Input.ActionRelease( "forward" );
					if ( player.GetNodeOrNull<Jetpack>( "Jetpack" ) is { Rolling: true } ) await Press( "surge" );
					break;
			}
			for ( var t = 0f; t < 4f && IsInstanceValid( crab ) && !crab.IsDead; t += 0.05f )
			{
				await Wait( 0.05f );
				var d = crab.GlobalPosition.DistanceTo( player.GlobalPosition );
				nearest = MathF.Min( nearest, d );
				farthest = MathF.Max( farthest, d );
			}
			var lost = hp - (IsInstanceValid( crab ) && !crab.IsDead ? crab.Health.Current : 0f);
			GD.Print( $"[autotest] netrobots: joiner {step}: puppet {lastId} lost {lost:0}, gap {gap:0.0} m, nearest {nearest:0.0}, farthest {farthest:0.0}" );
			if ( step == "harpoon" ) Check( gap - nearest > 2.5f, "the host's crab never came in on the joiner's line here" );
			if ( step == "bumper" )
			{
				Check( farthest - gap > 1.5f, "the popped crab didn't fly on the joiner" );
				// Left standing, the bumper would lure and pop the next crab before the roll gets to it.
				foreach ( var b in PopBumper.Of( player ) ) b.Break();
			}
			if ( step != "harpoon" && step != "grapple" ) Check( lost > 1f, $"the joiner's {step} hit never showed on its puppet" );
			// The host frees the crab after its look; wait for that.
			for ( var t = 0f; t < 12f && IsInstanceValid( crab ) && !crab.IsDead; t += 0.1f ) await Wait( 0.1f );
		}
	}

	/// <summary>
	/// The bosses on the joiner's Pinball-Bot: the Cave Warden hears its shots on the host and charges there; Davey's
	/// sink holds it and lets it mash free; King Raymond's ring stuns it.
	/// </summary>
	async Task NetBossesOnRobots( bool host, PlayerController other )
	{
		if ( host )
		{
			if ( !IsInstanceValid( other ) ) return;
			var scene = GetTree().CurrentScene;
			DevFlags.FreezeEnemies = false;
			var at = other.GlobalPosition;
			var warden = CaveWarden.Spawn( scene, Nav.Closest( player, at + new Vector3( 16f, 0f, 0f ) ), 15000f );
			await Wait( 6f );   // (the joiner's shots land meanwhile)
			// Its claw clap: the ring stuns (holds) the joiner a moment.
			if ( IsInstanceValid( warden ) && IsInstanceValid( other ) )
			{
				var claps = CaveWarden.Claps;
				var hitsBefore = Stingray.RingHits;
				// (It turns on its own between: placed and faced at the joiner again each try, until a ring lands.)
				for ( var tries = 0; tries < 6 && Stingray.RingHits == hitsBefore; tries++ )
				{
					warden.GlobalPosition = Nav.Closest( player, other.GlobalPosition + new Vector3( 4f, 0f, 0f ) );
					warden.GlobalBasis = Shapes.LookAt( (other.GlobalPosition - warden.GlobalPosition).Flat().SafeNormal() );
					warden.Force( CaveWarden.Act.Clap );
					for ( var t = 0f; t < 0.6f; t += 0.05f ) { await Wait( 0.05f ); warden.GlobalBasis = Shapes.LookAt( (other.GlobalPosition - warden.GlobalPosition).Flat().SafeNormal() ); }
					await Wait( 2f );
				}
				Check( Stingray.RingHits > hitsBefore, "the host's Cave Warden clap ring never reached the joiner" );
				GD.Print( $"[autotest] netrobots: host warden claps {CaveWarden.Claps - claps}, ring hits {Stingray.RingHits}, jumped {Stingray.RingJumps}, joiner {other.GlobalPosition.Y - (Sculpt.GroundAt( other.GlobalPosition ) is var gg && gg != float.MinValue ? gg : 0f):0.00} m up" );
			}
			if ( IsInstanceValid( warden ) ) warden.QueueFree();
			await Wait( 2f );
			if ( !IsInstanceValid( other ) ) return;
			at = other.GlobalPosition;
			var davey = DaveyJones.Spawn( scene, at + new Vector3( 0f, 1.5f, -3f ), 11000f );
			davey.OnlyWhenTold = true;
			await Wait( 2f );
			davey.ForceAttack( "sink" );
			await Wait( 9f );
			GD.Print( $"[autotest] netrobots: host Davey sinks done" );
			if ( IsInstanceValid( davey ) ) davey.QueueFree();
			await Wait( 2f );
			// A mimic octopus grabs the joiner: its own melee on its machine must cut it free here.
			if ( IsInstanceValid( other ) )
			{
				var cuts = MimicOctopus.Cuts;
				var grabs = MimicOctopus.Grabs;
				var mimic = MimicOctopus.Spawn( scene, Nav.Closest( player, other.GlobalPosition + new Vector3( 2.5f, 0f, 0f ) ), 600f );
				for ( var t = 0f; t < 15f && MimicOctopus.Cuts == cuts; t += 0.1f ) await Wait( 0.1f );
				GD.Print( $"[autotest] netrobots: host mimic grabs {MimicOctopus.Grabs - grabs}, cuts {MimicOctopus.Cuts - cuts}" );
				Check( MimicOctopus.Grabs > grabs, "the host's mimic never grabbed the joiner" );
				Check( MimicOctopus.Cuts > cuts, "the joiner's melee never cut the host's mimic's arm" );
				await Wait( 1f );
				if ( IsInstanceValid( mimic ) ) mimic.QueueFree();
				await Wait( 2f );
			}
			// Poseidon's whirlpool carries the joiner to him for the stab, then lets go.
			if ( IsInstanceValid( other ) )
			{
				var god = Poseidon.Spawn( scene, other.GlobalPosition + new Vector3( 0f, 2f, 10f ), 18000f );
				await Wait( 2.5f );
				for ( var tries = 0; tries < 3 && god.Stabs == 0; tries++ )
				{
					god.ForceAttack( "whirlpool" );
					for ( var t = 0f; t < 8f && god.Stabs == 0; t += 0.1f ) await Wait( 0.1f );
				}
				GD.Print( $"[autotest] netrobots: host Poseidon stabs {god.Stabs}" );
				Check( god.Stabs > 0, "the host's Poseidon whirlpool never carried the joiner in for a stab" );
				await Wait( 2f );
				if ( IsInstanceValid( god ) ) god.QueueFree();
				await Wait( 2f );
			}
			DevFlags.FreezeEnemies = true;
		}
		else
		{
			if ( player.Robot != RobotClass.PinballBot ) { RobotClass.Pick( RobotClass.PinballBot, player ); await Wait( 0.5f ); }   // back to Pinball-Bot for the bosses
			var launcher = player.GetNode<WeaponInventory>( "WeaponInventory" ).Weapons.FirstOrDefault( w => w.Pinball );
			if ( launcher is not null ) player.GetNode<WeaponInventory>( "WeaponInventory" ).Select( launcher, force: true );
			CaveWarden w = null;
			for ( var t = 0f; t < 20f && w is null; t += 0.1f ) { await Wait( 0.1f ); w = CaveWarden.All.FirstOrDefault( b => b.Puppet ); }
			Check( w is not null, "the host's Cave Warden never came" );
			var stunned = false;
			void WatchStun() => stunned |= player.Scripted && CaveWarden.All.Any( b => b.Puppet );
			// Shots into the sand away from it: noise.
			for ( var i = 0; i < 6; i++ )
			{
				player.EyeAngles = new Angles( -40f, player.EyeAngles.Yaw, 0f );
				Input.ActionPress( "attack1" ); await Wait( 0.4f ); Input.ActionRelease( "attack1" );
				await Wait( 0.6f );
			}
			for ( var t = 0f; t < 20f && CaveWarden.All.Any( b => b.Puppet ); t += 0.05f ) { await Wait( 0.05f ); WatchStun(); }
			GD.Print( $"[autotest] netrobots: joiner stunned by the warden's clap {stunned}, held now {player.Scripted}" );
			Check( stunned, "the host's Cave Warden clap never stunned the joiner" );
			DaveyJones davey = null;
			for ( var t = 0f; t < 20f && davey is null; t += 0.1f ) { await Wait( 0.1f ); davey = DaveyJones.All.FirstOrDefault( d => d.Puppet ); }
			Check( davey is not null, "the host's Davey never came" );
			var sunk = false;
			var freed = false;
			for ( var t = 0f; t < 12f; t += 0.05f )
			{
				await Wait( 0.05f );
				if ( DaveyJones.Sinking is not null )
				{
					sunk = true;
					Input.ActionPress( "jump" ); await Wait( 0.05f ); Input.ActionRelease( "jump" );
				}
				else if ( sunk ) { freed = true; break; }
			}
			GD.Print( $"[autotest] netrobots: joiner Davey sink {sunk}, mashed free {freed}, scripted {player.Scripted}" );
			Check( sunk, "the host's Davey never sank the joiner" );
			Check( freed && !player.Scripted, "the joiner never mashed free of Davey's sink" );
			for ( var t = 0f; t < 8f && DaveyJones.All.Any( d => d.Puppet ); t += 0.1f ) await Wait( 0.1f );
			// The mimic: held, swing until free.
			var held = false;
			var free = false;
			for ( var t = 0f; t < 20f && !free; t += 0.1f )
			{
				await Wait( 0.1f );
				if ( MimicOctopus.HoldingLocal is not null ) { held = true; Input.ActionPress( "melee" ); await Wait( 0.08f ); Input.ActionRelease( "melee" ); await Wait( 0.3f ); }
				else if ( held ) free = !player.Scripted;
			}
			GD.Print( $"[autotest] netrobots: joiner mimic held {held}, cut free {free}" );
			Check( held, "the host's mimic never held the joiner here" );
			Check( free, "the joiner never got free of the mimic" );
			// Poseidon: carried in his whirlpool (held), then let go near him, not left held.
			var carried = false;
			var start = player.GlobalPosition;
			for ( var t = 0f; t < 30f; t += 0.1f )
			{
				await Wait( 0.1f );
				carried |= player.Scripted && Poseidon.All.Any( g => g.Puppet );
				if ( carried && !player.Scripted ) break;
			}
			await Wait( 1f );
			GD.Print( $"[autotest] netrobots: joiner Poseidon carried {carried}, let go {!player.Scripted}, moved {player.GlobalPosition.DistanceTo( start ):0.0} m" );
			Check( carried, "the host's Poseidon whirlpool never carried the joiner" );
			Check( !player.Scripted, "the joiner was left held after Poseidon's stab" );
			for ( var t = 0f; t < 8f && Poseidon.All.Any( g => g.Puppet ); t += 0.1f ) await Wait( 0.1f );
		}
	}
}
