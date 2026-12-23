int failed = 0;
void Check(string name, bool ok) { Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {name}"); if (!ok) failed++; }
HandTests.Run(Check);
BotTests.Run(Check);
TableTests.Run(Check);
FixTests.Run(Check);
ExtrasTests.Run(Check);
NightTests.Run(Check);
Console.WriteLine(failed == 0 ? "ALL PASSED" : $"{failed} FAILED");
return failed;
