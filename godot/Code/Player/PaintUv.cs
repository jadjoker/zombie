using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Pins the robot's paint to its skin. The paint used to be an object space triplanar projection, but Godot bends a
/// skinned mesh before the material runs, so the pattern stayed still while the arms and legs moved under it (the
/// "paint glitches while it walks"). Instead each painted surface gets UVs from the same projection taken once in the
/// rest pose, per triangle (the axis its face points along), plus matching tangents for the normal map, and the
/// material reads plain UVs. Built once per mesh and shared.
/// </summary>
public static class PaintUv
{
	static readonly Dictionary<Mesh, ArrayMesh> made = new();

	/// <summary> True once this mesh carries the rest pose UVs. </summary>
	public static bool IsPinned( Mesh mesh ) => mesh is not null && made.TryGetValue( mesh, out var m ) && m == mesh;

	/// <summary> The mesh with rest pose UVs on the surfaces <paramref name="painted"/> picks; the original if it can't be done. </summary>
	public static Mesh Pinned( Mesh source, Func<Material, bool> painted )
	{
		if ( source is not ArrayMesh mesh || mesh.GetBlendShapeCount() > 0 ) return source;
		if ( made.TryGetValue( mesh, out var done ) ) return done;
		var result = new ArrayMesh();
		for ( var s = 0; s < mesh.GetSurfaceCount(); s++ )
		{
			var material = mesh.SurfaceGetMaterial( s );
			var format = mesh.SurfaceGetFormat( s );
			var arrays = mesh.SurfaceGetArrays( s );
			var flags = format & Mesh.ArrayFormat.FlagUse8BoneWeights;
			if ( painted( material ) && mesh.SurfaceGetPrimitiveType( s ) == Mesh.PrimitiveType.Triangles ) arrays = Project( arrays ) ?? arrays;
			result.AddSurfaceFromArrays( mesh.SurfaceGetPrimitiveType( s ), arrays, null, null, flags );
			result.SurfaceSetMaterial( s, material );
			result.SurfaceSetName( s, mesh.SurfaceGetName( s ) );
		}
		result.ResourceName = mesh.ResourceName;
		made[mesh] = result;
		made[result] = result;
		return result;
	}

	/// <summary> One triangle soup surface: every triangle its own three corners, projected along its face's main axis. </summary>
	static Godot.Collections.Array Project( Godot.Collections.Array arrays )
	{
		for ( var c = (int)Mesh.ArrayType.Custom0; c <= (int)Mesh.ArrayType.Custom3; c++ )
			if ( arrays[c].VariantType != Variant.Type.Nil ) return null;
		var pos = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		var nrm = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
		if ( pos.Length == 0 || nrm.Length != pos.Length ) return null;
		var index = arrays[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
		var count = index?.Length ?? pos.Length;
		int At( int i ) => index is null ? i : index[i];

		var colour = Has( arrays, Mesh.ArrayType.Color ) ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : null;
		var uv2 = Has( arrays, Mesh.ArrayType.TexUV2 ) ? arrays[(int)Mesh.ArrayType.TexUV2].AsVector2Array() : null;
		if ( colour is not null && colour.Length != pos.Length ) colour = null;
		if ( uv2 is not null && uv2.Length != pos.Length ) uv2 = null;
		var bones = arrays[(int)Mesh.ArrayType.Bones].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
		var weights = arrays[(int)Mesh.ArrayType.Weights].VariantType == Variant.Type.Nil ? null : arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
		var per = bones is null ? 0 : bones.Length / pos.Length;

		var outPos = new Vector3[count];
		var outNrm = new Vector3[count];
		var outUv = new Vector2[count];
		var outTan = new float[count * 4];
		var outColour = colour is null ? null : new Color[count];
		var outUv2 = uv2 is null ? null : new Vector2[count];
		var outBones = bones is null ? null : new int[count * per];
		var outWeights = weights is null ? null : new float[count * per];

		for ( var t = 0; t + 2 < count; t += 3 )
		{
			var a = pos[At( t )];
			var face = (pos[At( t + 1 )] - a).Cross( pos[At( t + 2 )] - a );
			var ax = MathF.Abs( face.X );
			var ay = MathF.Abs( face.Y );
			var az = MathF.Abs( face.Z );
			// The same planes and directions Godot's triplanar used, so the paint looks as it did, only it stays put.
			var axis = ax >= ay && ax >= az ? 0 : ay >= az ? 1 : 2;
			var (tangent, binormal) = axis switch
			{
				0 => (new Vector3( 0f, 0f, -1f ), new Vector3( 0f, -1f, 0f )),
				1 => (new Vector3( 1f, 0f, 0f ), new Vector3( 0f, 0f, 1f )),
				_ => (new Vector3( 1f, 0f, 0f ), new Vector3( 0f, -1f, 0f )),
			};
			for ( var k = 0; k < 3; k++ )
			{
				var i = t + k;
				var v = At( i );
				var p = pos[v];
				outPos[i] = p;
				outNrm[i] = nrm[v];
				outUv[i] = axis switch { 0 => new Vector2( -p.Z, -p.Y ), 1 => new Vector2( p.X, p.Z ), _ => new Vector2( p.X, -p.Y ) };
				var n = nrm[v];
				var tg = (tangent - n * n.Dot( tangent )).Normalized();
				if ( !tg.IsFinite() || tg.LengthSquared() < 0.5f ) tg = n.Cross( binormal ).Normalized();
				outTan[i * 4] = tg.X;
				outTan[i * 4 + 1] = tg.Y;
				outTan[i * 4 + 2] = tg.Z;
				outTan[i * 4 + 3] = n.Cross( tg ).Dot( binormal ) < 0f ? -1f : 1f;
				if ( outColour is not null ) outColour[i] = colour[v];
				if ( outUv2 is not null ) outUv2[i] = uv2[v];
				for ( var b = 0; b < per; b++ )
				{
					outBones[i * per + b] = bones[v * per + b];
					if ( outWeights is not null ) outWeights[i * per + b] = weights[v * per + b];
				}
			}
		}

		var result = new Godot.Collections.Array();
		result.Resize( (int)Mesh.ArrayType.Max );
		result[(int)Mesh.ArrayType.Vertex] = outPos;
		result[(int)Mesh.ArrayType.Normal] = outNrm;
		result[(int)Mesh.ArrayType.Tangent] = outTan;
		result[(int)Mesh.ArrayType.TexUV] = outUv;
		if ( outColour is not null ) result[(int)Mesh.ArrayType.Color] = outColour;
		if ( outUv2 is not null ) result[(int)Mesh.ArrayType.TexUV2] = outUv2;
		if ( outBones is not null ) result[(int)Mesh.ArrayType.Bones] = outBones;
		if ( outWeights is not null ) result[(int)Mesh.ArrayType.Weights] = outWeights;
		return result;
	}

	static bool Has( Godot.Collections.Array arrays, Mesh.ArrayType type ) => arrays[(int)type].VariantType != Variant.Type.Nil;
}
