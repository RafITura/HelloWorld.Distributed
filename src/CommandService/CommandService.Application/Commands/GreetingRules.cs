using FluentValidation;
using HelloWorld.CommandService.Domain;

namespace HelloWorld.CommandService.Application.Commands;

/// <summary>Validation rules that ask the domain types, so each business rule is written only once.</summary>
internal static class GreetingRules
{
    public static void ValidGreetingMessage<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Custom((input, context) =>
        {
            if (!GreetingMessage.TryCreate(input, out _, out var error))
            {
                context.AddFailure(GreetingMessage.Field, error);
            }
        });

    public static void ValidLanguageTag<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Custom((input, context) =>
        {
            if (!LanguageTag.TryCreate(input, out _, out var error))
            {
                context.AddFailure(LanguageTag.Field, error);
            }
        });
}
