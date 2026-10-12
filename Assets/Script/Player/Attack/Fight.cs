using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Fight : PlayerState
{
    public Fight(Player _player, PlayerStateMachine _stateMachine, PlayerStateId _id, string animBoolName) : base(_player, _stateMachine, _id, animBoolName)
    {

    }
}
