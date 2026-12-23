using System;
using UnityEngine;
using GameAvatar = Il2CppScheduleOne.AvatarFramework.Avatar;
using Random = UnityEngine.Random;

namespace TexasHoldem;

/// <summary>
/// Moves the head, eyes and hands of someone at the table. The game's own looking code turns the whole body towards the nearest player,
/// which fights with the chair every frame and makes them shake, so it's off while they sit here.
/// </summary>
internal sealed class Body
{
    private readonly GameAvatar _avatar;
    private readonly Transform _target;
    private readonly Transform? _before;
    private readonly float _odd = Random.value * 100;
    private Vector3 _at, _want;
    private float _hold;
    private string? _next;
    private float _when, _drinkUntil;

    public Body(GameAvatar avatar, Transform parent, Vector3 at)
    {
        _avatar = avatar;
        _target = new GameObject("Looks at").transform;
        _target.SetParent(parent, true);
        _at = _want = _target.position = at;
        var look = avatar.LookController;
        look.enabled = false;
        _before = look.Aim.solver.target;
        look.Aim.solver.target = _target;
    }

    public bool Alive => _avatar != null && _target != null;

    /// <summary>Looks somewhere, for at least this long.</summary>
    public void Look(Vector3 at, float hold = 0)
    {
        if (Time.time < _hold && hold <= 0) return;
        _want = at;
        if (hold > 0) _hold = Time.time + hold;
    }

    public void Do(string gesture, float wait = 0)
    {
        _next = gesture;
        _when = Time.time + wait;
    }

    /// <summary>Has a few sips.</summary>
    public void Drink(float seconds)
    {
        _avatar.Animation.SetBool("Drinking", true);
        _drinkUntil = Time.time + seconds;
    }

    public void Update()
    {
        if (_drinkUntil > 0 && Time.time >= _drinkUntil)
        {
            _drinkUntil = 0;
            _avatar.Animation.SetBool("Drinking", false);
        }
        if (_next != null && Time.time >= _when)
        {
            _avatar.Animation.SetTrigger(_next);
            _next = null;
        }
        // nobody holds their head perfectly still
        float t = Time.time * 0.35f + _odd;
        var drift = new Vector3(Mathf.PerlinNoise(t, 0) - 0.5f, Mathf.PerlinNoise(0, t) - 0.5f, Mathf.PerlinNoise(t, t) - 0.5f) * 0.14f;
        _at = Vector3.Lerp(_at, _want, 1 - Mathf.Exp(-5 * Time.deltaTime));
        _target.position = _at + drift;
        _avatar.Eyes.LookAt(_want);
    }

    /// <summary>Gives a real player's character back to the game.</summary>
    public void Free()
    {
        if (_avatar != null)
        {
            if (_drinkUntil > 0) _avatar.Animation.SetBool("Drinking", false);
            _avatar.LookController.Aim.solver.target = _before;
            _avatar.LookController.enabled = true;
        }
        if (_target != null) UnityEngine.Object.Destroy(_target.gameObject);
    }
}
