using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class FightOnStart : Fight
{
    public FightOnStart(Player _player, PlayerStateMachine _stateMachine, PlayerStateId _id, string animBoolName) : base(_player, _stateMachine, _id, animBoolName)
    {
    }
}
