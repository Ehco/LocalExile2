Console.OutputEncoding = System.Text.Encoding.UTF8;
// Keep the existing "poe2" prefix accepted by the private data generator.
return LevelGenTool.Poe2.Run(args.FirstOrDefault() == "poe2" ? args[1..] : args);
