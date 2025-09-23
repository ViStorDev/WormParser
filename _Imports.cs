global using Microsoft.AspNetCore.Mvc;
global using WebParser.Models;
global using WebParser.Helpers;
global using System.Text.RegularExpressions;
global using Serilog;                 
global using Serilog.Events;
global using Newtonsoft.Json;
global using HtmlAgilityPack; // Не забудьте додати цей using
global using System;
global using System.Linq;   // Для .Where, .ToList(), .ForEach
global using System.Net;    // Для WebUtility.HtmlDecode
global using System.Collections.Concurrent;
global using System.Text;