namespace MudServer.Core;

public sealed class ThreadSafeQueue<T>
{
    private readonly Queue<T> queue = new();
    private readonly object mutex = new();

    public void Push(T item)
    {
        lock (mutex)
        {
            queue.Enqueue(item);
            Monitor.Pulse(mutex);
        }
    }

    public bool TryPop(out T input)
    {
        lock (mutex)
        {
            if (queue.Count == 0)
            {
                input = default!;
                return false;
            }
            input = queue.Dequeue();
            return true;
        }
    }

    public bool TryPop(out T input, int timeoutMs)
    {
        lock (mutex)
        {
            while (queue.Count == 0)
            {
                if (!Monitor.Wait(mutex, timeoutMs))
                {
                    input = default!;
                    return false;
                }
            }
            input = queue.Dequeue();
            return true;
        }
    }

    public bool IsEmpty()
    {
        lock (mutex)
        {
            return queue.Count == 0;
        }
    }

    public int Size()
    {
        lock (mutex)
        {
            return queue.Count;
        }
    }
}
