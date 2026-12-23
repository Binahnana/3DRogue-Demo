namespace Game.HotUpdate
{
    /// <summary>僵尸有限状态机状态标识。</summary>
    public enum ZombieStateId
    {
        Idle = 0,
        Chase = 1,
        Attack = 2,
        Hit = 3,
        Dead = 4
    }
}
