if (args.Length == 0)
{
    Console.Error.WriteLine("usage: equiv <model.mdl>");
    return 1;
}

Console.WriteLine(EquivCheck.Run(args[0]));
return 0;
