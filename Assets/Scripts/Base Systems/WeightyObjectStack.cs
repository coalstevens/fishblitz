using UnityEngine;
using UnityEngine.Assertions;
using ReactiveUnity;

// Acceptance never pops the caller's stack. The caller consumes exactly once on success.
public interface IWeightyObjectReceiver : InteractInput.IInteractable
{
    bool TryAddItem(StoredWeightyObject item);
}

// A source can be interacted with while already carrying, provided it checks capacity.
public interface IWeightyObjectSource : InteractInput.IInteractable { }

public interface IWeightyObjectContainer : IWeightyObjectReceiver
{
    public WeightyObjectStack WeightyStack { get; }
}

[System.Serializable]
public class WeightyObjectStack
{
    public ReactiveStack<StoredWeightyObject> StoredObjects = new ReactiveStack<StoredWeightyObject>();
    public int CurrentWeight { get; private set; }
    private readonly Reactive<int> _capacity = new(0);
    public ReactiveBase<int> ReactiveCapacity => _capacity;
    public int Capacity
    {
        get => _capacity.Value;
        set => _capacity.Value = value;
    }

    public void Clear()
    {
        // Collection callbacks must observe the final weight, including on restore/reset.
        CurrentWeight = 0;
        StoredObjects.Clear();
    }

    public bool Push(StoredWeightyObject storedObject)
    {
        Assert.IsNotNull(storedObject);
        CurrentWeight += storedObject.Type.Weight;
        StoredObjects.Push(storedObject);
        return true;
    }

    public StoredWeightyObject Pop()
    {
        Assert.IsTrue(StoredObjects.Count > 0);
        CurrentWeight -= StoredObjects.Peek().Type.Weight;
        return StoredObjects.Pop();
    }

    public StoredWeightyObject Peek()
    {
        Assert.IsFalse(IsEmpty());
        return StoredObjects.Peek();
    }

    public bool IsEmpty()
    {
        if (StoredObjects.Count == 0)
        {
            Assert.IsTrue(CurrentWeight == 0);
            return true;
        }
        return false;
    }

    public int StoredCount => StoredObjects.Count;

    public bool HasEnoughSpace(int weight)
    {
        Assert.IsTrue(weight > 0);
        return weight + CurrentWeight <= Capacity;
    }
}
