namespace Game.HotUpdate
{
    /// <summary>玩家移动通道（下半身）状态标识。</summary>
    public enum PlayerLocomotionStateId
    {
        Idle = 0,
        Move = 1,
        Dead = 2
    }

    /// <summary>玩家动作通道（上半身/战斗与受击）状态标识。</summary>
    public enum PlayerActionStateId
    {
        Aim = 0,
        Shoot = 1,
        Reload = 2,
        Hit = 3,
        Dead = 4
    }
}
