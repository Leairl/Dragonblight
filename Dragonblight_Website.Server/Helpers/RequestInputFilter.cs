using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Dragonblight_Website.Server.Helpers;

//Checks every region, name and bracket a request has before its controller runs, in the address and in the body.
//They are found by the name of the parameter, so a new endpoint is covered when it uses the same names.
public class RequestInputFilter : IActionFilter
{
    private static readonly HashSet<string> Regions = ["us", "eu"];
    //guild pages and players who signed in with Battle.net can be from these too
    private static readonly HashSet<string> AllRegions = ["us", "eu", "kr", "tw"];
    private static readonly HashSet<string> AllRegionControllers = ["Guild", "Lfg"];

    private static readonly Dictionary<string, Func<string, bool>> Checks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["server"] = RequestInput.IsName,
        ["server2"] = RequestInput.IsName,
        ["realm"] = RequestInput.IsName,
        ["realmSlug"] = RequestInput.IsName,
        ["characterName"] = RequestInput.IsName,
        ["characterName2"] = RequestInput.IsName,
        ["characterSlug"] = RequestInput.IsName,
        ["guildSlug"] = RequestInput.IsName,
        ["bracket"] = RequestInput.IsBracket,
        ["bracketType"] = RequestInput.IsBracket,
        ["search"] = RequestInput.IsSearch,
    };

    public void OnActionExecuting(ActionExecutingContext context)
    {
        var regions = Regions;
        if (context.ActionDescriptor is ControllerActionDescriptor action && AllRegionControllers.Contains(action.ControllerName))
        {
            regions = AllRegions;
        }
        foreach (var (name, value) in context.ActionArguments.ToList())
        {
            if (value is string text)
            {
                if (name is "region" or "region2" && text != "")
                {
                    //the rest of the site compares regions and files them as they are
                    text = text.ToLowerInvariant();
                    context.ActionArguments[name] = text;
                }
                if (!IsAllowed(name, text, regions))
                {
                    Refuse(context, name);
                    return;
                }
                continue;
            }
            //a body
            if (value == null || value.GetType().Assembly != typeof(RequestInputFilter).Assembly || value.GetType().IsEnum)
            {
                continue;
            }
            foreach (var property in value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.PropertyType == typeof(string) && property.GetValue(value) is string part && !IsAllowed(property.Name, part, regions))
                {
                    Refuse(context, property.Name);
                    return;
                }
            }
        }
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }

    private static void Refuse(ActionExecutingContext context, string name)
        => context.Result = new BadRequestObjectResult(name + " is not valid");

    private static bool IsAllowed(string name, string value, HashSet<string> regions)
    {
        //left out of an optional filter
        if (value == "")
        {
            return true;
        }
        if (name.Equals("region", StringComparison.OrdinalIgnoreCase) || name.Equals("region2", StringComparison.OrdinalIgnoreCase))
        {
            return regions.Contains(value);
        }
        return !Checks.TryGetValue(name, out var check) || check(value);
    }
}
