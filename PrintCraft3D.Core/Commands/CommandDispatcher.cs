namespace PrintCraft3D.Commands;

/// <summary>A request from the user. Commands carry values only, so every user interface can send them.</summary>
public interface ICommand { }

/// <summary>Several commands that run as one step, and are undone as one.</summary>
public sealed record Batch(IReadOnlyList<ICommand> Commands) : ICommand;

/// <summary>Carries out one kind of command on <typeparamref name="TContext"/>, usually the open document.</summary>
public interface ICommandHandler<in TCommand, in TContext> where TCommand : ICommand
{
    CommandResult Handle(TCommand command, TContext context);
}

/// <summary>Wraps every command, for concerns all features share such as undo.</summary>
public interface ICommandBehavior<in TContext>
{
    CommandResult Invoke(TContext context, Func<CommandResult> next);
}

/// <summary>A vertical slice. It registers its own handlers, so adding a feature does not change existing ones.</summary>
public interface IFeature<TContext>
{
    void Register(CommandDispatcher<TContext> commands);
}

/// <summary>Routes commands to the features that handle them.</summary>
public sealed class CommandDispatcher<TContext>
{
    readonly Dictionary<Type, Func<ICommand, TContext, CommandResult>> handlers = new();
    readonly List<ICommandBehavior<TContext>> behaviors = new();

    public CommandDispatcher<TContext> Handle<TCommand>(ICommandHandler<TCommand, TContext> handler) where TCommand : ICommand
    {
        if (!handlers.TryAdd(typeof(TCommand), (command, context) => handler.Handle((TCommand)command, context)))
            throw new InvalidOperationException($"{typeof(TCommand).Name} already has a handler.");
        return this;
    }

    /// <summary>Adds a behavior. The first one added is the outermost.</summary>
    public CommandDispatcher<TContext> Use(ICommandBehavior<TContext> behavior)
    {
        behaviors.Add(behavior);
        return this;
    }

    public CommandDispatcher<TContext> Add(IEnumerable<IFeature<TContext>> features)
    {
        foreach (var feature in features) feature.Register(this);
        return this;
    }

    public CommandResult Dispatch(ICommand command, TContext context)
    {
        Func<CommandResult> run = () => Run(command, context);
        for (int i = behaviors.Count - 1; i >= 0; i--)
        {
            var (behavior, next) = (behaviors[i], run);
            run = () => behavior.Invoke(context, next);
        }
        return run();
    }

    CommandResult Run(ICommand command, TContext context)
    {
        if (command is Batch batch) return batch.Commands.Aggregate(CommandResult.Done, (result, step) => result.Then(Run(step, context)));
        return handlers.TryGetValue(command.GetType(), out var handle)
            ? handle(command, context)
            : throw new InvalidOperationException($"No feature handles {command.GetType().Name}.");
    }
}
