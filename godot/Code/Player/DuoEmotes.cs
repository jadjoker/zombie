using Godot;

/// <summary>
/// Duo emotes (friendslop, user's ask 12/11, #100): High five and Fist bump on the emote wheel (4 and 5) are held out
/// for <see cref="OfferTime"/>. A teammate in <see cref="Reach"/> meets it with use (E) or by picking the same emote:
/// both robots step in to <see cref="Gap"/>, face each other and play the hit (`Emote.HighFiveHit`/`FistBumpHit`): a
/// slap or a knock with the fingers blown up, a sound, sparks and a popup. Nobody comes: LEFT HANGING. The one who meets
/// it tells every machine (`Net.SendDuo`); each owner moves and turns its own robot, every machine shows it.
/// </summary>
public static class DuoEmotes
{
	public const float OfferTime = 6f, Reach = 2.4f, Gap = 1.05f, MeetTime = 0.22f;
	/// <summary> Tests: duo emotes met and offers left hanging (seen here). </summary>
	public static int Met, Hanging;
	/// <summary> HUD: a teammate in reach holding one out. </summary>
	public static PlayerSurvivor Partner { get; private set; }
	/// <summary> Tests: meet the offer in reach this frame. </summary>
	public static bool TestMeet;

	static readonly Dictionary<PlayerController, (Emote Offer, double At)> offers = new();
	static readonly Color Gold = new( 1f, 0.8f, 0.25f ), Grey = new( 0.65f, 0.7f, 0.75f );

	public static bool IsOffer( Emote e ) => e is Emote.HighFive or Emote.FistBump;

	/// <summary> Each frame, the local robot (`PlayerSurvivor.DownedStep`, while up). </summary>
	public static void LocalStep( PlayerSurvivor me )
	{
		Partner = null;
		var c = me.Controller;
		if ( me.IsAlive && me.Carrying is null )
		{
			var best = Reach;
			foreach ( var p in PlayerSurvivor.All )
			{
				if ( p == me || !p.IsAlive || p.Controller is not { } pc || !IsOffer( pc.Emote ) ) continue;
				var d = p.RealPosition.DistanceTo( me.RealPosition );
				if ( d < best ) { best = d; Partner = p; }
			}
			if ( Partner is { Controller: { } them } )
			{
				// Use meets it; picking the same one meets it too (if both hold one out, the lower peer id goes, once).
				var same = c.Emote == them.Emote && c.NetPeer < them.NetPeer;
				if ( TestMeet || same || (!IsOffer( c.Emote ) && c.In.JustPressed( "use" )) )
				{
					TestMeet = false;
					var kind = them.Emote;
					Do( me, Partner, kind );
					Net.Instance?.SendDuo( c.NetPeer, them.NetPeer, (int)kind );
				}
			}
		}
		// Every robot on this machine: an offer that ran out with nobody coming.
		foreach ( var p in PlayerSurvivor.All )
		{
			if ( p.Controller is not { } pc || !GodotObject.IsInstanceValid( pc ) ) continue;
			if ( IsOffer( pc.Emote ) ) { offers[pc] = (pc.Emote, pc.EmoteAt); continue; }
			if ( !offers.Remove( pc, out var o ) ) continue;
			if ( pc.Emote == Emote.None && Clock.Now - o.At >= OfferTime - 0.2 ) LeftHanging( p );
		}
	}

	/// <summary> Every machine: `a` met `b`'s offer. </summary>
	public static void Do( PlayerSurvivor a, PlayerSurvivor b, Emote kind )
	{
		if ( a?.Controller is null || b?.Controller is null || !IsOffer( kind ) ) return;
		Met++;
		var hit = kind == Emote.HighFive ? Emote.HighFiveHit : Emote.FistBumpHit;
		foreach ( var (x, other) in new[] { (a, b), (b, a) } )
		{
			var xc = x.Controller;
			offers.Remove( xc );
			if ( xc.IsRemote ) continue;
			// Step in (half the gap each, the other machine does the other half) and face each other.
			var d = (other.RealPosition - x.RealPosition) with { Y = 0f };
			var dist = d.Length();
			if ( dist < 0.01f ) continue;
			var dir = d / dist;
			if ( dist > Gap ) xc.GlobalPosition += dir * ((dist - Gap) * 0.5f);
			xc.EyeAngles = new Angles( 0f, Mathf.RadToDeg( MathF.Atan2( -dir.X, -dir.Z ) ), 0f );
			xc.PlayEmote( hit );
			if ( x == PlayerSurvivor.Local ) RunAwards.Mine.HighFives++;
		}
		// Where the hands meet, a moment in.
		var mid = (a.RealPosition + b.RealPosition) * 0.5f + Vector3.Up * (kind == Emote.HighFive ? 1.75f : 1.15f);
		var tree = a.Controller.GetTree();
		tree.CreateTimer( MeetTime ).Timeout += () =>
		{
			Sfx.Play( kind == Emote.HighFive ? "high_five" : "fist_bump", mid, 1f, Rng.Float( 0.95f, 1.06f ) );
			TeamPlay.Sparks( mid, Gold );
			PinballPopup.Show( mid + Vector3.Up * 0.3f, kind == Emote.HighFive ? "HIGH FIVE!" : "BOOM!", Gold, 0.9f );
			if ( AutoTest.Requested ) GD.Print( $"[autotest] duo: {a.Controller.Name} and {b.Controller.Name} {(kind == Emote.HighFive ? "high fived" : "fist bumped")}" );
		};
	}

	static void LeftHanging( PlayerSurvivor p )
	{
		Hanging++;
		var at = p.RealPosition + Vector3.Up * 2f;
		PinballPopup.Show( at, "LEFT HANGING", Grey, 0.8f );
		Sfx.Play( "drone_beep_2", at, 0.6f, 0.75f );
		if ( p == PlayerSurvivor.Local ) RunAwards.Mine.LeftHanging++;
		if ( AutoTest.Requested ) GD.Print( $"[autotest] duo: {p.Controller.Name} was left hanging" );
	}
}
