using Godot;

/// <summary>
/// The sunken liner's surfaces (12/6, user's ask: every wall and floor was one flat colour, which the room lights turned
/// into flat blocks). Photo-scanned CC0 textures from ambientCG (assets/textures/ship, see SOURCE.txt): colour, normal
/// and roughness maps, laid on with object space triplanar mapping (ship space, so planks run along the ship whatever
/// its heel). A material's colour tints its texture.
/// </summary>
public static class ShipTextures
{
	public const string Planks = "Planks037A", DarkWood = "WoodFloor064", Plates = "MetalPlates006", Rust = "Rust009",
		Paint = "PaintedMetal013", Tiles = "Tiles054", Carpet = "Fabric026", Wallpaper = "Wallpaper001C", Leather = "Leather037",
		Linen = "Fabric019", Scratched = "Metal038", Mud = "Ground054",
		Marble = "Marble021", BlackMarble = "Marble016", Rock = "Rock063", RoofTiles = "RoofingTiles013A";

	static Texture2D Map( string set, string kind )
	{
		var path = $"res://assets/textures/ship/{set}_{kind}.jpg";
		return ResourceLoader.Exists( path ) ? GD.Load<Texture2D>( path ) : null;
	}

	/// <summary>
	/// A ship material from a scanned set: `size` is how many ship units one repeat covers (a ship unit is
	/// <see cref="ShipWreck.Scale"/> metres). Falls back to the plain colour if the set is missing.
	/// </summary>
	public static StandardMaterial3D Scanned( string set, Color tint, float size, float metal = 0f, float normal = 1f )
	{
		var colour = Map( set, "color" );
		if ( colour is null ) return new StandardMaterial3D { AlbedoColor = tint, Roughness = 0.75f, Metallic = metal };
		var m = new StandardMaterial3D
		{
			AlbedoColor = tint, AlbedoTexture = colour, Metallic = metal, Roughness = 1f,
			RoughnessTexture = Map( set, "rough" ), RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Red,
			Uv1Triplanar = true, Uv1WorldTriplanar = false, Uv1TriplanarSharpness = 4f, Uv1Scale = Vector3.One / size,
			TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
		};
		if ( Map( set, "normal" ) is { } n ) { m.NormalEnabled = true; m.NormalTexture = n; m.NormalScale = normal; }
		return m;
	}
}
