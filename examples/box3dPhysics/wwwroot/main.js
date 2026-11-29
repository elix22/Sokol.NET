// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

import { dotnet } from './_framework/dotnet.js'

// The page URL query stands in for the desktop command line (SampleHost.ParseArgs, WEB branch):
//   ?sweep=<filter|*>&frames=<n>[&start=<index>]   run the in-app sweep, "sweep ok/FAIL" lines go to the console
//   ?sample=<index>   ?noui=1   ?frames=<n> (without sweep: quit after n frames)
const query = new URLSearchParams(window.location.search);
const appArgs = [];
if (query.has('sweep')) {
    appArgs.push('--sweep', query.get('sweep') || '*', query.get('frames') || '60');
    if (query.has('start')) appArgs.push('--start', query.get('start'));
} else if (query.has('frames')) {
    appArgs.push('--frames', query.get('frames'));
}
if (query.has('sample')) appArgs.push('--sample', query.get('sample'));
if (query.has('noui')) appArgs.push('--noui');

const { setModuleImports, getAssemblyExports, getConfig, runMain } = await dotnet
    .withDiagnosticTracing(false)
    .withApplicationArguments(...appArgs)
    .create();

var canvas = document.getElementById('canvas');
dotnet.instance.Module["canvas"] = canvas;

function SetRendererSize (width, height) {
    console.log('Engine renderer size changed to', width, height);
}
function GetUserAgent()
{
    return navigator.userAgent;
}

dotnet.instance.Module["SetRendererSize"] = SetRendererSize;
dotnet.instance.Module["GetUserAgent"]=GetUserAgent;

// We're ready to run, so let's remove the spinner
const loading_div = document.getElementById('spinner');
loading_div.remove();

const downloading = document.getElementById('Downloading');
downloading.remove();

await runMain();