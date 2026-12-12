using Godot;

/// <summary> The emotes (T, or hold the pad's D-pad down): what each is called and how long it plays. </summary>
public enum Emote { None, Griddy, Wave, Wank, HighFive, FistBump, HighFiveHit, FistBumpHit }

public static class Emotes
{
	public static readonly (Emote Id, string Name, float Seconds)[] All =
	{
		(Emote.Griddy, "The Griddy", 5f),
		(Emote.Wave, "Wave hi", 2.4f),
		(Emote.Wank, "Wanker", 3f),
		(Emote.HighFive, "High five", DuoEmotes.OfferTime),   // duo emotes (#100): held out for a teammate (`DuoEmotes`)
		(Emote.FistBump, "Fist bump", DuoEmotes.OfferTime),
	};
	/// <summary> Played when a duo emote is met, not on the wheel. </summary>
	static readonly (Emote Id, string Name, float Seconds)[] Hidden =
	{
		(Emote.HighFiveHit, "High five!", 1.3f),
		(Emote.FistBumpHit, "Fist bump!", 1.3f),
	};

	public static float Length( Emote e )
	{
		foreach ( var x in All ) if ( x.Id == e ) return x.Seconds;
		foreach ( var x in Hidden ) if ( x.Id == e ) return x.Seconds;
		return 0f;
	}
	public static string Name( Emote e ) { foreach ( var x in All ) if ( x.Id == e ) return x.Name; return ""; }
}

/// <summary>
/// The emotes on the robot rig, in the same character space as the mouse 4 move poses (inches; x forward, y to the
/// left, z up). The Griddy (after the user's clip): first the hands up round the eyes like glasses, bobbing, then low and
/// hunched it steps from foot to foot, each foot's heel kicked up behind while the other arm is flung out wide and low,
/// bouncing on every step, the other arm swung loose behind (no ball held, user's ask) (`Griddy`). Wave hi: the right arm up, the hand swinging side to side. Wanker: the old rude
/// taunt, a loose fist shaken in front of the chest. The gun is put away while one plays. Started by
/// <see cref="PlayerController.PlayEmote"/>; online the others see it too (Net).
/// </summary>
public partial class PlayerRig
{
	float emoteBlend;

	/// <summary> The emote playing on this robot and how far into it (0 when none). </summary>
	Emote Playing => controller.Emote;
	float EmoteTime => (float)(Clock.Now - controller.EmoteAt);

	void EmoteBlends( float dt )
	{
		var on = Playing != Emote.None && (survivor?.IsAlive ?? true);
		emoteBlend = MathX.Approach( emoteBlend, on ? 1f : 0f, dt * (on ? 7f : 5f) );
	}

	bool EmoteHidesGun => emoteBlend > 0.2f;

	const float GoggleTime = 1.3f, GriddyStepRate = 2.2f;

	/// <summary>
	/// Where the Griddy is at <paramref name="t"/>: how far into the stepping (0 in the glasses, 1 stepping), the step
	/// wave (+1 the left heel kicked back and the right arm out, -1 the other way) and how far the hips drop (metres).
	/// </summary>
	static (float step, float wave, float drop) Griddy( float t )
	{
		var step = Ease( MathX.Clamp( (t - GoggleTime + 0.15f) / 0.3f, 0f, 1f ) );
		var wave = MathF.Sin( MathF.PI * GriddyStepRate * MathF.Max( 0f, t - GoggleTime ) );
		var glassesBob = MathF.Abs( MathF.Sin( t * 2.4f * MathF.PI ) ) * 0.025f;
		var stepBounce = MathF.Abs( wave ) * 0.045f;
		var drop = 0.05f - glassesBob + step * (0.1f - stepBounce + glassesBob);
		return (step, wave, drop);
	}

	/// <summary> The body: the Griddy drops low, bounces with each step and turns into the flung arm. </summary>
	void EmoteFrame( float dt, Basis yawRot, Vector3 feet, float hips, ref Basis rot, ref Vector3 pos )
	{
		EmoteBlends( dt );
		if ( emoteBlend < 0.001f || Playing != Emote.Griddy ) return;
		var e = Ease( emoteBlend );
		var (step, wave, drop) = Griddy( EmoteTime );
		// Upright (the hunch is in the spine), so the ground stays level in character space for the feet.
		var turn = new Angles( 0f, -wave * 14f * step * e, wave * 3f * step * e ).ToBasis();
		rot = yawRot * turn;
		pos = feet + Vector3.Up * (hips - drop * e) - rot * (Vector3.Up * hips);
	}

	Basis EmoteSpine( Basis spineRot )
	{
		if ( emoteBlend < 0.001f ) return spineRot;
		var t = EmoteTime;
		return Playing switch
		{
			Emote.Griddy => SAng( (6f + 18f * Griddy( t ).step) * emoteBlend, 0f, 0f ) * spineRot,   // hunched over the steps
			Emote.Wank => SAng( 4f * emoteBlend, 0f, MathF.Sin( t * 14f ) * 2f * emoteBlend ) * spineRot,
			_ => spineRot,
		};
	}

	Basis EmoteHead( Basis head )
	{
		if ( emoteBlend < 0.001f ) return head;
		var t = EmoteTime;
		return Playing switch
		{
			Emote.Griddy => SAng( (-4f - 14f * Griddy( t ).step + MathF.Sin( t * 4.8f * MathF.PI ) * 4f) * emoteBlend, Griddy( t ).wave * 10f * Griddy( t ).step * emoteBlend, 0f ) * head,
			Emote.Wave => SAng( -5f * emoteBlend, 0f, MathF.Sin( t * 6f ) * 6f * emoteBlend ) * head,
			Emote.Wank => SAng( 0f, 0f, 10f * emoteBlend ) * head,   // a cocky tilt
			Emote.HighFive or Emote.FistBump => SAng( -6f * emoteBlend, 0f, MathF.Sin( t * 3f ) * 8f * emoteBlend ) * head,   // eager, waiting
			Emote.HighFiveHit or Emote.FistBumpHit => SAng( -10f * emoteBlend, 0f, 0f ) * head,
			_ => head,
		};
	}

	void EmoteArm( string s, float side, Vector3 shoulder, float reach, ref Vector3 wristRef, ref Vector3 poleRef )
	{
		if ( emoteBlend < 0.001f ) return;
		var t = EmoteTime;
		var w = Ease( emoteBlend );
		var wrist = wristRef; var pole = poleRef;
		void To( Vector3 target, Vector3 bend )
		{
			wrist = wrist.Lerp( target, w );
			pole = pole.Normalized().Lerp( bend.Normalized(), w );
		}
		switch ( Playing )
		{
			case Emote.Griddy:
			{
				var (step, wave, _) = Griddy( t );
				// The glasses: both hands up round the eyes, finger and thumb in a ring, elbows out.
				var glasses = shoulder + new Vector3( 8f, -side * 3.5f, 12f + MathF.Sin( t * 4.8f * MathF.PI ) * 0.8f );
				// Stepping: the arms pump in turn, nothing held. This arm is flung out wide and low while the other side's heel
				// kicks back, then swings loose behind the hip while the other arm goes out.
				var swing = ((s == "L" ? -wave : wave) + 1f) * 0.5f;
				swing = swing * swing * (3f - 2f * swing);
				var back = shoulder + new Vector3( -9f, side * 5f, -reach * 0.72f );
				var flung = shoulder + new Vector3( -3f, side * reach * 0.82f, -reach * 0.5f );
				var stepping = back.Lerp( flung, swing );
				var bend = new Vector3( 0.2f, side, -0.8f ).Lerp( new Vector3( -0.5f, side * 0.3f, -1f ), step );
				To( glasses.Lerp( stepping, step ), bend );
				break;
			}
			case Emote.Wave:
				if ( s == "R" )
				{
					var sway = MathF.Sin( t * 9f );
					To( shoulder + new Vector3( 2f, side * (3f + 4f * sway), reach * 0.8f ), new Vector3( 0f, side, -0.6f ) );
				}
				break;
			case Emote.HighFive:
				// Held up high, palm out, bouncing a little: come on...
				if ( s == "R" ) To( shoulder + new Vector3( reach * 0.3f, -side * 1f, reach * 0.85f + MathF.Abs( MathF.Sin( t * 5f ) ) * 1.5f ), new Vector3( 0f, side, -0.6f ) );
				break;
			case Emote.FistBump:
				// A fist held out at chest height.
				if ( s == "R" ) To( shoulder + new Vector3( reach * 0.75f, -side * 4f, -reach * 0.15f + MathF.Sin( t * 5f ) * 0.8f ), new Vector3( -0.4f, side, -0.6f ) );
				break;
			case Emote.HighFiveHit:
				if ( s == "R" )
				{
					// Up, then swung forward to the middle to meet the other hand, held, and the arm drops.
					var up = shoulder + new Vector3( reach * 0.3f, -side * 1f, reach * 0.85f );
					var slap = shoulder + new Vector3( reach * 0.85f, -side * 6f, reach * 0.4f );
					To( up.Lerp( slap, Ease( MathX.Clamp( t / DuoEmotes.MeetTime, 0f, 1f ) ) ), new Vector3( 0f, side, -0.6f ) );
				}
				break;
			case Emote.FistBumpHit:
				if ( s == "R" )
				{
					// Punched forward to the knock, then the fingers blow up: the hand flies up and out.
					var held = shoulder + new Vector3( reach * 0.6f, -side * 4f, -reach * 0.15f );
					var knock = shoulder + new Vector3( reach * 0.9f, -side * 5f, -reach * 0.1f );
					var boom = shoulder + new Vector3( reach * 0.45f, side * reach * 0.5f, reach * 0.35f );
					var hit = Ease( MathX.Clamp( t / DuoEmotes.MeetTime, 0f, 1f ) );
					var blow = Ease( MathX.Clamp( (t - DuoEmotes.MeetTime - 0.05f) / 0.3f, 0f, 1f ) );
					To( held.Lerp( knock, hit ).Lerp( boom, blow ), new Vector3( -0.4f, side, -0.6f ) );
				}
				break;
			case Emote.Wank:
				if ( s == "R" )
				{
					// A loose fist in front of the chest, shaken up and down.
					var shake = MathF.Sin( t * 22f ) * 2.2f;
					To( shoulder + new Vector3( reach * 0.55f, -side * 3f, -reach * 0.35f + shake ), new Vector3( -0.5f, side, -0.6f ) );
				}
				else To( shoulder + new Vector3( 1f, side * 4f, -reach * 0.9f ), new Vector3( -0.3f, side, -1f ) );   // the other hand on the hip
				break;
		}
		wristRef = wrist; poleRef = pole;
	}

	void EmoteLeg( string s, float side, Vector3 hip, float length, ref Vector3 ankleRef, ref Vector3 poleRef )
	{
		if ( emoteBlend < 0.001f || Playing != Emote.Griddy ) return;
		var t = EmoteTime;
		var w = Ease( emoteBlend );
		var (step, wave, drop) = Griddy( t );
		// The ground in character space: the body is kept upright, so it is the stood foot raised by the hips' drop.
		var ground = ankleRef + new Vector3( 0f, 0f, drop * w / U.In );
		// This side's heel kicked up behind (left on +wave), the other foot planted under the hip.
		var kick = MathF.Max( 0f, s == "L" ? wave : -wave );
		kick = kick * kick * (3f - 2f * kick) * step;
		var planted = ground + new Vector3( 1.5f * step, 0f, 0f );
		var kicked = ground + new Vector3( -10f, side * 1f, 14f );
		var target = planted.Lerp( kicked, kick );
		ankleRef = ankleRef.Lerp( target, w );
		poleRef = poleRef.Lerp( new Vector3( 30f, side * 4f, 0f ), w );
	}
}
