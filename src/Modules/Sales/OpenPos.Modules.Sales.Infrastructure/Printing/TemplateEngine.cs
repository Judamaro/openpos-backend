// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>
/// Logic-less Mustache through Stubble.Core with the abstract print commands (TIC-01 RN-3): the sections <c>{{#bold}}</c>, <c>{{#center}}</c>,
/// <c>{{#right}}</c>, <c>{{#big}}</c>, <c>{{#cols}}left|right{{/cols}}</c>, <c>{{#qr}}content{{/qr}}</c> and the tags <c>{{rule}}</c>,
/// <c>{{cut}}</c>, <c>{{drawer}}</c>, <c>{{logo}}</c>. Output is not HTML-escaped.
/// </summary>
internal sealed class TemplateEngine
{
    private static readonly Stubble.Core.StubbleVisitorRenderer Renderer = new Stubble.Core.Builders.StubbleBuilder().Configure(settings => settings.SetEncodingFunction(value => value)).Build();

    /// <summary>Renders a template with its data.</summary>
    /// <param name="body">The Mustache body.</param>
    /// <param name="data">The data (command markers are added).</param>
    /// <returns>The marked-up text, or TEMPLATE_INVALID.</returns>
    public Result<string> Render(string body, IDictionary<string, object?> data)
    {
        var syntax = TemplateSyntaxValidator.Validate(body);
        if (syntax.IsFailure)
        {
            return syntax.Error;
        }

        var model = new Dictionary<string, object?>(data)
        {
            ["bold"] = Wrap(PrintMarkers.BoldOn, PrintMarkers.BoldOff),
            ["center"] = Wrap(PrintMarkers.CenterOn, PrintMarkers.CenterOff),
            ["right"] = Wrap(PrintMarkers.RightOn, PrintMarkers.RightOff),
            ["big"] = Wrap(PrintMarkers.BigOn, PrintMarkers.BigOff),
            ["cols"] = Wrap(PrintMarkers.ColsOn, PrintMarkers.ColsOff),
            ["qr"] = Wrap(PrintMarkers.QrOn, PrintMarkers.QrOff),
            ["rule"] = PrintMarkers.Rule.ToString(),
            ["cut"] = PrintMarkers.Cut.ToString(),
            ["logo"] = PrintMarkers.Logo.ToString(),
        };
        model.TryAdd("drawer", string.Empty);
        try
        {
            return Renderer.Render(body, model);
        }
        catch (Stubble.Core.Exceptions.StubbleException exception)
        {
            return PrintingErrors.TemplateInvalid(exception.Message, 1, 1);
        }
    }

    private static Func<string, object> Wrap(char open, char close) => text => open + text + close;
}
