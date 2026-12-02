using Godot;

/// <summary>
/// --modelboard --glb: instead of video loops, each model is saved as a .glb with its motion baked into named clips,
/// for the 3D review board. While a loop runs, every part's local transform (and every bone's pose) is sampled 15
/// times a second; at the end the creature is frozen, its custom shader materials are flattened to a plain colour,
/// lights and particles go, and the clips are written as an AnimationPlayer with it through GLTFDocument.
/// The root's travel across the sand is dropped (clips play in place); its turn and rise are kept.
/// </summary>
public partial class AutoTest
{
	bool boardGlb;
	bool boardKeep;   // props that belong to the level go back after their export
	Baker baker;

	sealed class Baker
	{
		public readonly Node3D Root, Subject;
		public readonly string Name;
		public bool Keep;   // the player's rig: export it and put it back, never free it
		public readonly List<Node3D> Nodes = new();
		public readonly List<Skeleton3D> Skeletons = new();
		public readonly List<MultiMeshInstance3D> Multis = new();   // the fish swarm draws its fish as instances
		readonly Transform3D start;
		public readonly List<(string Name, List<Transform3D[]> Frames, List<Transform3D[][]> Bones, List<Transform3D[][]> Multi)> Clips = new();

		public Baker( Node3D subject, Node3D root, string name )
		{
			Subject = subject;
			Root = root;
			Name = name;
			start = root.GlobalTransform;
			foreach ( var n in root.FindChildren( "*", "", true, false ) )
				if ( n is Node3D n3 ) { Nodes.Add( n3 ); if ( n is Skeleton3D s ) Skeletons.Add( s ); if ( n is MultiMeshInstance3D mm && mm.Multimesh?.Mesh is not null ) Multis.Add( mm ); }
		}

		public void Begin( string clip ) => Clips.Add( (clip, new List<Transform3D[]>(), new List<Transform3D[][]>(), new List<Transform3D[][]>()) );

		public void Sample()
		{
			if ( Clips.Count == 0 || !IsInstanceValid( Root ) ) return;
			var (_, frames, bones, multi) = Clips[^1];
			var row = new Transform3D[Nodes.Count + 1];
			// The root in its starting frame, without its slide across the sand.
			var rel = start.AffineInverse() * Root.GlobalTransform;
			row[0] = new Transform3D( rel.Basis, new Vector3( 0f, rel.Origin.Y, 0f ) );
			for ( var i = 0; i < Nodes.Count; i++ )
			{
				var n = Nodes[i];
				if ( !IsInstanceValid( n ) ) { row[i + 1] = frames.Count > 0 ? frames[^1][i + 1] : Transform3D.Identity; continue; }
				// Top-level nodes (the robot's guns) hold a world transform: keep it relative to the parent like the rest.
				var t = n.TopLevel && n.GetParent() is Node3D up ? up.GlobalTransform.AffineInverse() * n.GlobalTransform : n.Transform;
				if ( !n.Visible ) t = new Transform3D( t.Basis.Orthonormalized().Scaled( Vector3.One * 0.0001f ), t.Origin );
				row[i + 1] = t;
			}
			frames.Add( row );
			var b = new Transform3D[Skeletons.Count][];
			for ( var s = 0; s < Skeletons.Count; s++ )
			{
				var sk = Skeletons[s];
				if ( !IsInstanceValid( sk ) ) { b[s] = bones.Count > 0 ? bones[^1][s] : Array.Empty<Transform3D>(); continue; }
				b[s] = new Transform3D[sk.GetBoneCount()];
				for ( var k = 0; k < b[s].Length; k++ ) b[s][k] = sk.GetBonePose( k );
			}
			bones.Add( b );
			var m = new Transform3D[Multis.Count][];
			for ( var s = 0; s < Multis.Count; s++ )
			{
				var mm = IsInstanceValid( Multis[s] ) ? Multis[s].Multimesh : null;
				var count = mm is null ? 0 : Math.Min( MaxInstances, mm.VisibleInstanceCount < 0 ? mm.InstanceCount : mm.VisibleInstanceCount );
				m[s] = new Transform3D[count];
				for ( var k = 0; k < count; k++ ) m[s][k] = mm.GetInstanceTransform( k );
			}
			multi.Add( m );
		}
		public const int MaxInstances = 60;
	}

	/// <summary> Starts (or keeps) the baker for this subject; a new subject writes out the last one first. </summary>
	async Task BakeFor( Node3D subject, string model, string anim, string label, bool keep = false )
	{
		if ( subject is null || !IsInstanceValid( subject ) || subject is PlayerController ) return;
		if ( baker is not null && baker.Subject != subject ) await WriteGlb();
		if ( baker is null && subject is Creature )
		{
			// Some creatures (Bloober, Squilien) put each segment at the scene's root: gather them under the creature
			// first (their code places them by global position, so they carry on as before).
			foreach ( var part in GetTree().CurrentScene.GetChildren().OfType<CreaturePart>().Where( p => p.Creature == subject ).ToList() )
				part.Reparent( subject, true );
		}
		baker ??= new Baker( subject, VisualRoot( subject ), $"{model}__{anim}" ) { Keep = keep || boardKeep };
		baker.Begin( label );
	}

	/// <summary> Creatures built from parts hang them on their own rig node outside the creature: that is the model. </summary>
	static Node3D VisualRoot( Node3D subject )
	{
		for ( var t = subject.GetType(); t is not null; t = t.BaseType )
			if ( t.GetField( "rig", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public )?.GetValue( subject ) is Node3D rig
				&& IsInstanceValid( rig ) && !subject.IsAncestorOf( rig ) ) return rig;
		return subject;
	}

	static readonly Dictionary<MeshInstance3D, Color> probed = new();
	SubViewport probeView;

	/// <summary>
	/// The real colour of every part painted by a custom shader: each is drawn on its own in a small viewport under
	/// flat white ambient light (no sun, fog or tone mapping), 64 to a frame, and its pixels averaged.
	/// </summary>
	async Task ProbeColours( IEnumerable<MeshInstance3D> meshes )
	{
		var list = meshes.Where( m => IsInstanceValid( m ) && m.Mesh is not null && (m.MaterialOverride is ShaderMaterial
			|| Enumerable.Range( 0, m.Mesh.GetSurfaceCount() ).Any( s => (m.GetSurfaceOverrideMaterial( s ) ?? m.Mesh.SurfaceGetMaterial( s )) is ShaderMaterial )) ).ToList();
		if ( list.Count == 0 ) return;
		const int Grid = 8, Cell = 64;
		if ( probeView is null )
		{
			probeView = new SubViewport { Size = new Vector2I( Grid * Cell, Grid * Cell ), OwnWorld3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Msaa3D = Viewport.Msaa.Disabled };
			AddChild( probeView );
			var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 1f, TonemapMode = Godot.Environment.ToneMapper.Linear };
			probeView.AddChild( new WorldEnvironment { Environment = env } );
			probeView.AddChild( new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = Grid * 2f, Position = new Vector3( 0f, 0f, 50f ), Far = 200f, Current = true } );
		}
		for ( var start = 0; start < list.Count; start += Grid * Grid )
		{
			var batch = list.Skip( start ).Take( Grid * Grid ).Where( m => IsInstanceValid( m ) && !m.IsQueuedForDeletion() ).ToList();
			var holder = new Node3D();
			probeView.AddChild( holder );
			for ( var k = 0; k < batch.Count; k++ )
			{
				var src = batch[k];
				var dup = new MeshInstance3D { Mesh = src.Mesh, MaterialOverride = src.MaterialOverride, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
				holder.AddChild( dup );
				for ( var s = 0; s < src.Mesh.GetSurfaceCount(); s++ ) dup.SetSurfaceOverrideMaterial( s, src.GetSurfaceOverrideMaterial( s ) );
				foreach ( var u in RenderingServer.InstanceGeometryGetShaderParameterList( src.GetInstance() ) )
				{
					var name = u["name"].AsStringName();
					dup.SetInstanceShaderParameter( name, src.GetInstanceShaderParameter( name ) );
				}
				var box = src.GetAabb();
				var size = MathF.Max( 0.001f, MathF.Max( box.Size.X, MathF.Max( box.Size.Y, box.Size.Z ) ) );
				var scale = 1.4f / size;
				var cell = new Vector3( (k % Grid) * 2f - Grid + 1f, Grid - 1f - (k / Grid) * 2f, 0f );
				var basis = new Basis( Vector3.Up, 0.5f ) * new Basis( Vector3.Right, 0.35f ) * Basis.FromScale( Vector3.One * scale );
				dup.Transform = new Transform3D( basis, cell - basis * box.GetCenter() );
			}
			probeView.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
			await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw );
			await ToSignal( RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw );
			var img = probeView.GetTexture().GetImage();
			for ( var k = 0; k < batch.Count; k++ )
			{
				float r = 0, g = 0, b = 0, a = 0; var n = 0;
				int x0 = (k % Grid) * Cell, y0 = (k / Grid) * Cell;
				for ( var y = y0; y < y0 + Cell; y++ )
					for ( var x = x0; x < x0 + Cell; x++ )
					{
						var c = img.GetPixel( x, y );
						if ( c.A < 0.05f ) continue;
						r += c.R; g += c.G; b += c.B; a += c.A; n++;
					}
				if ( n > 4 && IsInstanceValid( batch[k] ) ) probed[batch[k]] = new Color( r / n, g / n, b / n, MathF.Min( 1f, a / n + 0.1f ) );
			}
			holder.QueueFree();
		}
	}

	static readonly string[] ColourNames = { "colour", "color", "albedo", "skin", "tint", "body", "base", "top", "back", "c", "deep", "blue", "teal", "white", "shell" };

	/// <summary> A plain material in a custom shader's main colour, so the .glb shows it. </summary>
	static StandardMaterial3D Flatten( ShaderMaterial sm, GeometryInstance3D owner )
	{
		if ( owner is MeshInstance3D pm && probed.TryGetValue( pm, out var seen ) )
			return new StandardMaterial3D { AlbedoColor = seen, Roughness = 0.7f, Transparency = seen.A < 0.95f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled };
		Color? found = null, glow = null;
		var uniforms = sm.Shader?.GetShaderUniformList() ?? new Godot.Collections.Array();
		var named = new Dictionary<string, Color>();
		foreach ( var u in uniforms )
		{
			var d = u.AsGodotDictionary();
			var name = d["name"].AsString();
			Variant v = sm.GetShaderParameter( name );
			try { var iv = owner.GetInstanceShaderParameter( name ); if ( iv.VariantType != Variant.Type.Nil ) v = iv; } catch { }
			if ( v.VariantType == Variant.Type.Color ) named[name] = v.AsColor();
			else if ( v.VariantType == Variant.Type.Vector3 ) { var x = v.AsVector3(); named[name] = new Color( x.X, x.Y, x.Z ); }
			else if ( v.VariantType == Variant.Type.Vector4 ) { var x = v.AsVector4(); named[name] = new Color( x.X, x.Y, x.Z, x.W ); }
		}
		foreach ( var n in ColourNames ) if ( named.TryGetValue( n, out var c ) ) { found = c; break; }
		found ??= named.Values.Cast<Color?>().FirstOrDefault();
		if ( named.TryGetValue( "glow", out var g ) ) glow = g;
		var m = new StandardMaterial3D { AlbedoColor = found ?? new Color( 0.6f, 0.6f, 0.65f ), Roughness = 0.7f };
		if ( glow is { } gl && found is null ) { m.EmissionEnabled = true; m.Emission = gl; }
		return m;
	}

	static Material Plain( Material mat, GeometryInstance3D owner ) => mat switch
	{
		ShaderMaterial sm => Flatten( sm, owner ),
		BaseMaterial3D bm => Lean( bm ),
		null => null,
		_ => new StandardMaterial3D { AlbedoColor = new Color( 0.6f, 0.6f, 0.65f ) },
	};

	static readonly Dictionary<Texture2D, Texture2D> smallTextures = new();
	static readonly Dictionary<BaseMaterial3D, StandardMaterial3D> leanMaterials = new();

	/// <summary> Only the colour map, at most 256 px and shared: the .glb embeds every texture of every material. </summary>
	static StandardMaterial3D Lean( BaseMaterial3D bm )
	{
		if ( leanMaterials.TryGetValue( bm, out var done ) ) return done;
		var m = new StandardMaterial3D
		{
			AlbedoColor = bm.AlbedoColor, Roughness = bm.Roughness, Metallic = bm.Metallic, Transparency = bm.Transparency,
			EmissionEnabled = bm.EmissionEnabled, Emission = bm.Emission, VertexColorUseAsAlbedo = bm.VertexColorUseAsAlbedo,
			CullMode = bm.CullMode, ShadingMode = bm.ShadingMode,
		};
		if ( bm.AlbedoTexture is { } tex )
		{
			if ( !smallTextures.TryGetValue( tex, out var small ) )
			{
				var img = tex.GetImage();
				if ( img is not null )
				{
					img = (Image)img.Duplicate();
					if ( img.IsCompressed() ) img.Decompress();
					if ( img.GetWidth() > 256 ) img.Resize( 256, Math.Max( 1, img.GetHeight() * 256 / img.GetWidth() ) );
					small = ImageTexture.CreateFromImage( img );
				}
				smallTextures[tex] = small;
			}
			m.AlbedoTexture = small;
			m.Uv1Scale = bm.Uv1Scale;
			m.Uv1Offset = bm.Uv1Offset;
			m.Uv1Triplanar = bm.Uv1Triplanar;
		}
		leanMaterials[bm] = m;
		return m;
	}

	/// <summary> Writes the current baker's subject as a .glb with its clips, then lets it go. </summary>
	async Task WriteGlb()
	{
		var b = baker;
		baker = null;
		if ( b is null || b.Clips.All( c => c.Frames.Count < 2 ) || !IsInstanceValid( b.Root ) || !b.Root.IsInsideTree() || b.Root.IsQueuedForDeletion() ) return;
		var root = b.Root;
		var all = root.FindChildren( "*", "", true, false ).Prepend( root ).ToList();
		var modes = all.Select( n => n.ProcessMode ).ToList();
		var tops = b.Nodes.Where( n => IsInstanceValid( n ) && n.TopLevel ).ToList();
		var home = root.GetParent();
		var homeTransform = root.Transform;
		var homeTop = root.TopLevel;
		foreach ( var n in all ) n.ProcessMode = ProcessModeEnum.Disabled;
		foreach ( var n in tops ) n.TopLevel = false;
		root.TopLevel = false;

		// A clean holder at the origin: the model under it, the clips beside it.
		var holder = new Node3D { Name = "Model" };
		GetTree().CurrentScene.AddChild( holder );
		root.GetParent()?.RemoveChild( root );
		holder.AddChild( root );
		root.Transform = Transform3D.Identity;

		// The rest pose is the first sampled frame.
		var clips = b.Clips.Where( c => c.Frames.Count > 1 ).ToList();
		var first = clips[0].Frames[0];
		for ( var i = 0; i < b.Nodes.Count; i++ ) if ( IsInstanceValid( b.Nodes[i] ) ) b.Nodes[i].Transform = first[i + 1];
		root.Transform = first[0];

		// The fish swarm's fish are instances of one mesh: real nodes for the .glb, the instance drawing switched off.
		var fishNodes = new List<(MeshInstance3D Node, int Multi, int Index)>();
		for ( var s = 0; s < b.Multis.Count; s++ )
		{
			var mm = b.Multis[s];
			if ( !IsInstanceValid( mm ) || mm.Multimesh?.Mesh is not { } fishMesh ) continue;
			var firstRow = clips[0].Multi.Count > 0 ? clips[0].Multi[0][s] : Array.Empty<Transform3D>();
			// A plain node in the multimesh's place: the exporter skips the children of an empty multimesh node.
			var school = new Node3D { Name = $"{mm.Name} Fish", Transform = mm.Transform };
			mm.GetParent().AddChild( school );
			for ( var k = 0; k < Baker.MaxInstances; k++ )
			{
				var fish = new MeshInstance3D { Name = $"{mm.Name}_{k}", Mesh = fishMesh, MaterialOverride = mm.MaterialOverride };
				school.AddChild( fish );
				fish.Transform = k < firstRow.Length ? firstRow[k] : new Transform3D( Basis.FromScale( Vector3.One * 0.0001f ), Vector3.Zero );
				fishNodes.Add( (fish, s, k) );
			}
			mm.Multimesh = null;
		}

		await ProbeColours( root.FindChildren( "*", "MeshInstance3D", true, false ).OfType<MeshInstance3D>() );

		// Out with what a .glb can't carry or the viewer doesn't want; plain colours in.
		var removed = new List<(Node Node, Node Parent, int Index)>();
		var mats = new List<(MeshInstance3D Mesh, Material Over, Material[] Surfaces, Material Overlay)>();
		foreach ( var n in root.FindChildren( "*", "", true, false ) )
		{
			if ( n is Light3D or GpuParticles3D or CpuParticles3D or Decal or Label3D or Sprite3D or AudioStreamPlayer3D or CollisionShape3D || (n is MultiMeshInstance3D mmi && mmi.Multimesh is not null) )
			{
				var parent = n.GetParent();
				removed.Add( (n, parent, n.GetIndex()) );
				parent?.RemoveChild( n );
				continue;
			}
			if ( n is not MeshInstance3D mi || mi.Mesh is null ) continue;
			mats.Add( (mi, mi.MaterialOverride, Enumerable.Range( 0, mi.Mesh.GetSurfaceCount() ).Select( mi.GetSurfaceOverrideMaterial ).ToArray(), mi.MaterialOverlay) );
			if ( mi.MaterialOverride is { } over ) mi.MaterialOverride = Plain( over, mi );
			for ( var s = 0; s < mi.Mesh.GetSurfaceCount(); s++ )
			{
				var mat = mi.GetSurfaceOverrideMaterial( s ) ?? mi.Mesh.SurfaceGetMaterial( s );
				if ( mat is not null ) mi.SetSurfaceOverrideMaterial( s, Plain( mat, mi ) );
			}
			mi.MaterialOverlay = null;
		}

		// The clips: a track per part and channel that moves at all, keyed 15 times a second.
		var player = new AnimationPlayer { Name = "Clips" };
		holder.AddChild( player );
		player.RootNode = player.GetPathTo( holder );
		var library = new AnimationLibrary();
		var paths = new List<NodePath> { new( root.Name ) };
		foreach ( var n in b.Nodes ) paths.Add( IsInstanceValid( n ) && n.IsInsideTree() && holder.IsAncestorOf( n ) ? holder.GetPathTo( n ) : null );
		const float Step = 1f / 15f;
		static bool Same( Vector3 a, Vector3 c ) => (a - c).LengthSquared() < 1e-8f;
		var tracks = 0;
		foreach ( var (name, frames, bones, multi) in clips )
		{
			var anim = new Animation { Length = (frames.Count - 1) * Step, LoopMode = Animation.LoopModeEnum.Linear };
			for ( var i = 0; i < paths.Count; i++ )
			{
				if ( paths[i] is null ) continue;
				var pos = frames.Select( f => f[i].Origin ).ToList();
				var rot = frames.Select( f => f[i].Basis.Orthonormalized().GetRotationQuaternion() ).ToList();
				var scl = frames.Select( f => f[i].Basis.Scale ).ToList();
				// Constant across every clip: the rest pose already holds it.
				bool Moves<T>( Func<Transform3D[], T> pick, Func<T, T, bool> same ) =>
					clips.SelectMany( c => c.Frames ).Any( f => !same( pick( f ), pick( first ) ) );
				if ( Moves( f => f[i].Origin, Same ) ) tracks += Track( anim, paths[i], Animation.TrackType.Position3D, pos.Select( v => (Variant)v ).ToList() );
				if ( Moves( f => f[i].Basis.Orthonormalized().GetRotationQuaternion(), ( a, c ) => MathF.Abs( a.Dot( c ) ) > 0.99999f ) )
					tracks += Track( anim, paths[i], Animation.TrackType.Rotation3D, rot.Select( v => (Variant)v ).ToList() );
				if ( Moves( f => f[i].Basis.Scale, Same ) ) tracks += Track( anim, paths[i], Animation.TrackType.Scale3D, scl.Select( v => (Variant)v ).ToList() );
			}
			for ( var s = 0; s < b.Skeletons.Count; s++ )
			{
				var sk = b.Skeletons[s];
				if ( !IsInstanceValid( sk ) || !holder.IsAncestorOf( sk ) ) continue;
				var skPath = holder.GetPathTo( sk ).ToString();
				for ( var k = 0; k < sk.GetBoneCount(); k++ )
				{
					var keys = bones.Select( f => f[s].Length > k ? f[s][k] : Transform3D.Identity ).ToList();
					var path = new NodePath( $"{skPath}:{sk.GetBoneName( k )}" );
					tracks += Track( anim, path, Animation.TrackType.Position3D, keys.Select( t => (Variant)t.Origin ).ToList() );
					tracks += Track( anim, path, Animation.TrackType.Rotation3D, keys.Select( t => (Variant)t.Basis.Orthonormalized().GetRotationQuaternion() ).ToList() );
				}
			}
			foreach ( var (fish, s, k) in fishNodes )
			{
				var keys = multi.Select( f => f[s].Length > k ? f[s][k] : new Transform3D( Basis.FromScale( Vector3.One * 0.0001f ), Vector3.Zero ) ).ToList();
				var path = holder.GetPathTo( fish );
				tracks += Track( anim, path, Animation.TrackType.Position3D, keys.Select( t => (Variant)t.Origin ).ToList() );
				tracks += Track( anim, path, Animation.TrackType.Rotation3D, keys.Select( t => (Variant)t.Basis.Orthonormalized().GetRotationQuaternion() ).ToList() );
				tracks += Track( anim, path, Animation.TrackType.Scale3D, keys.Select( t => (Variant)t.Basis.Scale ).ToList() );
			}
			library.AddAnimation( name, anim );
		}
		player.AddAnimationLibrary( "", library );

		var dir = System.IO.Path.Combine( shots, "glb" );
		System.IO.Directory.CreateDirectory( dir );
		var file = System.IO.Path.Combine( dir, b.Name + ".glb" );
		var doc = new GltfDocument();
		var state = new GltfState();
		var err = doc.AppendFromScene( holder, state );
		if ( err == Error.Ok ) err = doc.WriteToFilesystem( state, file );
		System.IO.File.AppendAllText( System.IO.Path.Combine( dir, "manifest.tsv" ), $"{b.Name}\t{string.Join( ",", clips.Select( c => c.Name ) )}\n" );
		GD.Print( $"[autotest] modelboard glb: {b.Name} {clips.Count} clips, {tracks} tracks, {err}" );
		probed.Clear();
		if ( !b.Keep )
		{
			foreach ( var (n, _, _) in removed ) n.QueueFree();
			holder.QueueFree();
			return;
		}
		// The player's rig goes back as it was.
		player.QueueFree();
		foreach ( var (n, parent, index) in removed.AsEnumerable().Reverse() ) { parent?.AddChild( n ); parent?.MoveChild( n, Math.Min( index, parent.GetChildCount() - 1 ) ); }
		foreach ( var (mi, over, surfaces, overlay) in mats )
		{
			mi.MaterialOverride = over;
			mi.MaterialOverlay = overlay;
			for ( var s = 0; s < surfaces.Length; s++ ) mi.SetSurfaceOverrideMaterial( s, surfaces[s] );
		}
		holder.RemoveChild( root );
		home?.AddChild( root );
		root.Transform = homeTransform;
		root.TopLevel = homeTop;
		foreach ( var n in tops ) if ( IsInstanceValid( n ) ) n.TopLevel = true;
		for ( var i = 0; i < all.Count; i++ ) if ( IsInstanceValid( all[i] ) ) all[i].ProcessMode = modes[i];
		holder.QueueFree();
	}

	static int Track( Animation anim, NodePath path, Animation.TrackType type, List<Variant> keys )
	{
		var t = anim.AddTrack( type );
		anim.TrackSetPath( t, path );
		for ( var k = 0; k < keys.Count; k++ ) anim.TrackInsertKey( t, k / 15f, keys[k] );
		return 1;
	}
}
