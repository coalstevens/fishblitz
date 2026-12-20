using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;

// This class could be more efficient, but do i care? no 
public class CarriedObjectsAnimatorController : MonoBehaviour
{
    private WeightyObjectStack _playerCarriedObjects;
    List<Action> _unsubscribeHooks = new();
    private readonly HashSet<string> _inFlight = new();

    /// <summary>Presentation only: the carried record stays owned/saved by PlayerCarry.</summary>
    public void SetItemInFlight(string persistentId, bool inFlight)
    {
        if (inFlight) _inFlight.Add(persistentId);
        else _inFlight.Remove(persistentId);
        if (_playerCarriedObjects != null) UpdateStackItemRenderers();
    }

    public bool TryGetItemRenderer(StoredWeightyObject item, out SpriteRenderer renderer)
    {
        renderer = null;
        if (_playerCarriedObjects == null) return false;
        int i = 0;
        foreach (var stored in _playerCarriedObjects.StoredObjects)
        {
            if (stored == item)
            {
                renderer = transform.GetChild(i).GetComponent<SpriteRenderer>();
                return renderer != null;
            }
            i++;
        }
        return false;
    }

    private void OnEnable()
    {
        var playerCarry = GetComponentInParent<PlayerCarry>();
        Assert.IsNotNull(playerCarry);
        _playerCarriedObjects = playerCarry.CarriedStack;
        UpdateStackItemRenderers();
        _unsubscribeHooks.Add(_playerCarriedObjects.StoredObjects.OnChange(_ => UpdateStackItemRenderers()));
    }

    private void OnDisable()
    {
        foreach (var hook in _unsubscribeHooks)
            hook();
        _unsubscribeHooks.Clear();
    }

    // TODO: Height of carried objects tower... is there a limit? 
    private void UpdateStackItemRenderers()
    {
        Assert.IsTrue(transform.childCount > _playerCarriedObjects.StoredObjects.Count, "There are not enough child objects to display the carried objects");

        int i = 0;
        foreach (StoredWeightyObject carriedObject in _playerCarriedObjects.StoredObjects)
        {
            Transform _child = transform.GetChild(i);
            _child.gameObject.SetActive(true);
            var renderer = _child.GetComponent<SpriteRenderer>();
            renderer.sprite = carriedObject.Type.NSCarry;
            renderer.enabled = !_inFlight.Contains(carriedObject.Record.PersistentID);
            // _child.GetComponent<SpriteRenderer>().sprite = carriedObject.Type.EWCarry;
            i++;
        }

        for (; i < transform.childCount; i++)
        {
            Transform _child = transform.GetChild(i);
            _child.gameObject.SetActive(false);
        }
    }
}
