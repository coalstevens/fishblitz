using UnityEngine;
using UnityEngine.Assertions;
using ReactiveUnity;

public interface IWeightyObjectContainer : InteractInput.IInteractable
{
    public WeightyObjectStack WeightyStack { get; }
    public bool TryAddItem(StoredWeightyObject item);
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
