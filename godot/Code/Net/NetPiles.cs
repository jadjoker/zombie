using Godot;

/// <summary> Junk piles online (<see cref="JunkPile"/>): joiners send their hits to the host, the host sends every pile's stage. </summary>
public partial class Net
{
	public void SendPileHit( int id, float damage ) { if ( Connected && IsClient ) RpcId( 1, MethodName.PileHit, id, damage ); }

	[Rpc( MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable, TransferChannel = 4 )]
	void PileHit( int id, float damage ) { if ( IsHost ) JunkPile.HitRemote( id, damage ); }

	public void SendPileList( int area, byte[] stages ) { if ( Connected && IsHost && peers.Count > 0 ) Rpc( MethodName.PileList, area, stages ); }

	[Rpc( MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable, TransferChannel = 4 )]
	void PileList( int area, byte[] stages ) => JunkPile.ApplyList( area, stages );
}
