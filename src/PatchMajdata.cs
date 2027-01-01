// SPDX-License-Identifier: GPL-3.0-or-later
// Builds maidit-k v1.0.7 from the supplied Majdata v4.3.1 assemblies.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

internal static class PatchMajdata
{
    private const string Version = "1.0.7";
    private static ModuleDefinition Module;
    private static TypeDefinition Note;

    private static IEnumerable<TypeDefinition> AllTypes(TypeDefinition type)
    {
        yield return type;
        foreach (TypeDefinition nested in type.NestedTypes)
            foreach (TypeDefinition descendant in AllTypes(nested)) yield return descendant;
    }

    private static IEnumerable<TypeDefinition> AllTypes() { return Module.Types.SelectMany(AllTypes); }
    private static TypeDefinition Type(string name) { return AllTypes().Single(t => t.Name == name); }
    private static MethodDefinition Method(TypeDefinition type, string name) { return type.Methods.Single(m => m.Name == name); }
    private static FieldDefinition Field(TypeDefinition type, string name) { return type.Fields.Single(f => f.Name == name); }
    private static FieldDefinition AddField(TypeDefinition type, string name, TypeReference fieldType)
    {
        FieldDefinition field = new FieldDefinition(name, FieldAttributes.Public, fieldType);
        type.Fields.Add(field);
        return field;
    }
    private static FieldDefinition Flag(TypeDefinition type, string name) { return AddField(type, name, Module.TypeSystem.Boolean); }

    private static MethodReference StringMethod(string name, TypeReference result, params TypeReference[] arguments)
    {
        MethodReference method = new MethodReference(name, result, Module.TypeSystem.String) { HasThis = true };
        foreach (TypeReference argument in arguments) method.Parameters.Add(new ParameterDefinition(argument));
        return method;
    }

    private static void InsertBefore(MethodDefinition method, Instruction anchor, IEnumerable<Instruction> instructions)
    {
        ILProcessor il = method.Body.GetILProcessor();
        foreach (Instruction instruction in instructions) il.InsertBefore(anchor, instruction);
    }

    private static void BeforeReturns(MethodDefinition method, Func<Instruction[]> make)
    {
        // Keep branch targets and exception boundaries pointing at the original return.
        foreach (Instruction ret in method.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToArray())
        {
            Instruction[] added = make();
            ret.OpCode = OpCodes.Nop;
            foreach (Instruction instruction in added.Concat(new[] { Instruction.Create(OpCodes.Ret) }).Reverse())
                method.Body.GetILProcessor().InsertAfter(ret, instruction);
        }
    }

    private static void RedirectBranches(MethodDefinition method, Instruction oldTarget, Instruction newTarget)
    {
        foreach (Instruction instruction in method.Body.Instructions)
        {
            if (instruction.Operand == oldTarget) instruction.Operand = newTarget;
            Instruction[] targets = instruction.Operand as Instruction[];
            if (targets != null)
                for (int i = 0; i < targets.Length; i++) if (targets[i] == oldTarget) targets[i] = newTarget;
        }
    }

    private static void ExpandBranches()
    {
        Dictionary<OpCode, OpCode> branches = new Dictionary<OpCode, OpCode> {
            {OpCodes.Br_S,OpCodes.Br}, {OpCodes.Brtrue_S,OpCodes.Brtrue}, {OpCodes.Brfalse_S,OpCodes.Brfalse},
            {OpCodes.Beq_S,OpCodes.Beq}, {OpCodes.Bne_Un_S,OpCodes.Bne_Un}, {OpCodes.Bge_S,OpCodes.Bge},
            {OpCodes.Bge_Un_S,OpCodes.Bge_Un}, {OpCodes.Bgt_S,OpCodes.Bgt}, {OpCodes.Bgt_Un_S,OpCodes.Bgt_Un},
            {OpCodes.Ble_S,OpCodes.Ble}, {OpCodes.Ble_Un_S,OpCodes.Ble_Un}, {OpCodes.Blt_S,OpCodes.Blt},
            {OpCodes.Blt_Un_S,OpCodes.Blt_Un}, {OpCodes.Leave_S,OpCodes.Leave} };
        foreach (MethodDefinition method in AllTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
            foreach (Instruction instruction in method.Body.Instructions)
            {
                OpCode expanded;
                if (branches.TryGetValue(instruction.OpCode, out expanded)) instruction.OpCode = expanded;
            }
    }

    private static MethodDefinition AddMineAnswerMethod()
    {
        TypeDefinition window = Type("MainWindow");
        TypeDefinition timing = Type("SoundEffectTiming");
        FieldDefinition queue = Field(window,"waitToBePlayed");
        MethodDefinition source = Method(window,"generateSoundEffectList");
        MethodReference count = new MethodReference("get_Count",Module.TypeSystem.Int32,queue.FieldType) { HasThis = true };
        MethodReference item = (MethodReference)source.Body.Instructions.First(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "get_Item" && ((MethodReference)i.Operand).DeclaringType.FullName.Contains("SoundEffectTiming")).Operand;
        MethodReference add = (MethodReference)source.Body.Instructions.First(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "Add" && ((MethodReference)i.Operand).DeclaringType.FullName.Contains("SoundEffectTiming")).Operand;
        MethodReference abs = (MethodReference)AllTypes().SelectMany(t => t.Methods).Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
            .First(i => i.Operand is MethodReference && ((MethodReference)i.Operand).DeclaringType.FullName == "System.Math" && ((MethodReference)i.Operand).Name == "Abs" && ((MethodReference)i.Operand).ReturnType.MetadataType == MetadataType.Double).Operand;
        MethodDefinition helper = new MethodDefinition("AddMineAnswer",MethodAttributes.Private|MethodAttributes.HideBySig,Module.TypeSystem.Void);
        helper.Parameters.Add(new ParameterDefinition("time",ParameterAttributes.None,Module.TypeSystem.Double));
        window.Methods.Add(helper);
        VariableDefinition index = new VariableDefinition(Module.TypeSystem.Int32);
        VariableDefinition sound = new VariableDefinition(timing);
        helper.Body.Variables.Add(index);
        helper.Body.Variables.Add(sound);
        helper.Body.InitLocals = true;
        Instruction compare = Instruction.Create(OpCodes.Ldloc,index);
        Instruction loop = Instruction.Create(OpCodes.Ldarg_0);
        Instruction next = Instruction.Create(OpCodes.Ldloc,index);
        List<Instruction> body = new List<Instruction> {
            Instruction.Create(OpCodes.Br,compare), loop,Instruction.Create(OpCodes.Ldfld,queue),Instruction.Create(OpCodes.Ldloc,index),Instruction.Create(OpCodes.Callvirt,item),Instruction.Create(OpCodes.Stloc,sound),
            Instruction.Create(OpCodes.Ldloc,sound),Instruction.Create(OpCodes.Ldfld,Field(timing,"time")),Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Sub),Instruction.Create(OpCodes.Call,abs),Instruction.Create(OpCodes.Ldc_R8,.001),Instruction.Create(OpCodes.Bge_Un,next),
            Instruction.Create(OpCodes.Ldloc,sound),Instruction.Create(OpCodes.Ldc_I4_1),Instruction.Create(OpCodes.Stfld,Field(timing,"hasAnswer")),Instruction.Create(OpCodes.Ret),
            next,Instruction.Create(OpCodes.Ldc_I4_1),Instruction.Create(OpCodes.Add),Instruction.Create(OpCodes.Stloc,index),
            compare,Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,queue),Instruction.Create(OpCodes.Callvirt,count),Instruction.Create(OpCodes.Blt,loop),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,queue),Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Ldc_I4_1) };
        MethodDefinition constructor = timing.Methods.Single(m => m.IsConstructor);
        for (int i = 2; i < constructor.Parameters.Count; i++) body.Add(Instruction.Create(OpCodes.Ldc_I4_0));
        body.Add(Instruction.Create(OpCodes.Newobj,constructor));
        body.Add(Instruction.Create(OpCodes.Callvirt,add));
        body.Add(Instruction.Create(OpCodes.Ret));
        foreach (Instruction instruction in body) helper.Body.GetILProcessor().Append(instruction);
        return helper;
    }

    private static void PatchWaveform(ModuleDefinition preview)
    {
        MethodDefinition draw = Type("MainWindow").Methods.Single(m => m.Name.StartsWith("<DrawWave>b__"));
        VariableDefinition pen = draw.Body.Variables.Single(v => v.VariableType.FullName == "System.Drawing.Pen");
        VariableDefinition note = draw.Body.Variables.Single(v => v.VariableType.FullName == Note.FullName);
        Instruction firstNote = draw.Body.Instructions.First(i => i.OpCode == OpCodes.Stloc_S && i.Operand == note);
        Instruction lastNote = draw.Body.Instructions.Last(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "MoveNext" && ((MethodReference)i.Operand).DeclaringType.FullName.Contains("SimaiNote"));
        int pathOffset = draw.Body.Instructions.First(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "isSlideBreak").Offset;
        MethodReference setter = (MethodReference)draw.Body.Instructions.First(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "set_Color" && ((MethodReference)i.Operand).DeclaringType.FullName == "System.Drawing.Pen").Operand;
        TypeDefinition previewType = preview.Types.Single(t => t.Name == "MajdataPreviewBar");
        Instruction waveColor = draw.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "get_Green");
        waveColor.Operand = Module.ImportReference(Method(previewType,"WaveColor"));
        Instruction durationRead = draw.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "slideTime");
        Instruction drawSlide = draw.Body.Instructions.SkipWhile(i => i != durationRead).First(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "DrawLine");
        Instruction sampleRead = durationRead.Next;
        Instruction pixelRead = sampleRead.Next.Next.Next;
        Instruction firstSampleRead = draw.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "slideStartTime").Next.Next.Next;
        VariableDefinition timing = (VariableDefinition)draw.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "getNotes").Previous.Operand;
        // The bar only skipped marks to its right. Three checks are for beats and timing lines, the last one is for notes.
        Instruction[] distances = draw.Body.Instructions.Where(i => i.OpCode == OpCodes.Sub && i.Next.Next.Operand is FieldReference && ((FieldReference)i.Next.Next.Operand).Name == "deltatime" && i.Next.Next.Next.Next.OpCode.Name.StartsWith("bgt") && !i.Next.Next.Next.Next.OpCode.Name.StartsWith("bgt.un")).ToArray();
        if (distances.Length != 4) throw new InvalidOperationException("Unexpected waveform drawing.");
        foreach (Instruction distance in distances)
        {
            bool notes = distance == distances[3];
            if (notes) InsertBefore(draw,distance,new[] {
                Instruction.Create(OpCodes.Ldloc,timing),Instruction.Create(OpCodes.Ldfld,Field(Type("SimaiTimingPoint"),"notesContent")),
                Instruction.Create(OpCodes.Ldloc,timing),Instruction.Create(OpCodes.Ldfld,Field(Type("SimaiTimingPoint"),"currentBpm")),Instruction.Create(OpCodes.Ldloc,timing) });
            distance.OpCode = OpCodes.Call;
            distance.Operand = Module.ImportReference(Method(previewType,notes ? "AwayNotes" : "Away"));
        }
        Instruction curve = Type("MainWindow").Methods.Single(m => m.Name.StartsWith("<DrawFFT>b__")).Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "DrawCurve");
        curve.OpCode = OpCodes.Call;
        curve.Operand = Module.ImportReference(Method(previewType,"DrawSpectrum"));
        Instruction picture = Type("MainWindow").Methods.Single(m => m.Name.StartsWith("<DrawFFT>b__")).Body.Instructions.Single(i => i.OpCode == OpCodes.Newobj && ((MethodReference)i.Operand).DeclaringType.Name == "WriteableBitmap");
        picture.OpCode = OpCodes.Call;
        picture.Operand = Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataEditorHooks"),"SpectrumPicture"));
        foreach (string[] mark in new[] { new[] {"DrawEllipse","DrawTap"}, new[] {"DrawRectangle","DrawTouch"} })
        {
            Instruction shape = draw.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == mark[0]);
            shape.OpCode = OpCodes.Call;
            shape.Operand = Module.ImportReference(Method(previewType,mark[1]));
        }
        Instruction wave = draw.Body.Instructions.First(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "DrawLines");
        wave.OpCode = OpCodes.Call;
        wave.Operand = Module.ImportReference(Method(previewType,"DrawWave"));
        InsertBefore(draw,wave,new[] {Instruction.Create(OpCodes.Ldloc,draw.Body.Variables.Single(v => v.VariableType.FullName == "System.Drawing.Bitmap"))});
        Instruction begin = draw.Body.Instructions[0];
        InsertBefore(draw,begin,new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataEditorHooks"),"BarIsCurrent"))),
            Instruction.Create(OpCodes.Brfalse,begin),Instruction.Create(OpCodes.Ret) });
        InsertBefore(draw,drawSlide,new[] {
            Instruction.Create(OpCodes.Ldloc,note),Instruction.Create(OpCodes.Ldfld,Field(Note,"noteContent")),
            Instruction.Create(OpCodes.Ldloc,note),Instruction.Create(OpCodes.Ldfld,Field(Note,"slideStartTime")),
            Instruction.Create(OpCodes.Ldloc,note),Instruction.Create(OpCodes.Ldfld,Field(Note,"slideTime")),
            Instruction.Create(OpCodes.Ldloc,timing),Instruction.Create(OpCodes.Ldfld,Field(Type("SimaiTimingPoint"),"currentBpm")),
            Instruction.Create(OpCodes.Ldloc,(VariableDefinition)sampleRead.Operand),
            Instruction.Create(OpCodes.Ldloc,(VariableDefinition)firstSampleRead.Operand),
            Instruction.Create(OpCodes.Ldloc,(VariableDefinition)pixelRead.Operand) });
        drawSlide.OpCode = OpCodes.Call;
        drawSlide.Operand = Module.ImportReference(Method(previewType,"DrawSlide"));
        MethodReference argb = new MethodReference("FromArgb",setter.Parameters[0].ParameterType,setter.Parameters[0].ParameterType);
        for (int i = 0; i < 3; i++) argb.Parameters.Add(new ParameterDefinition(Module.TypeSystem.Int32));
        MethodDefinition helper = new MethodDefinition("SetMineWaveformColor",MethodAttributes.Private|MethodAttributes.Static|MethodAttributes.HideBySig,Module.TypeSystem.Void);
        helper.Parameters.Add(new ParameterDefinition(pen.VariableType));
        helper.Parameters.Add(new ParameterDefinition(setter.Parameters[0].ParameterType));
        helper.Parameters.Add(new ParameterDefinition(Note));
        helper.Parameters.Add(new ParameterDefinition(Module.TypeSystem.Boolean));
        Type("MainWindow").Methods.Add(helper);
        Instruction head = Instruction.Create(OpCodes.Ldarg_2);
        Instruction color = Instruction.Create(OpCodes.Ldc_I4,180);
        Instruction normal = Instruction.Create(OpCodes.Ldarg_0);
        foreach (Instruction instruction in new[] {
            Instruction.Create(OpCodes.Ldarg_3),Instruction.Create(OpCodes.Brfalse,head),Instruction.Create(OpCodes.Ldarg_2),Instruction.Create(OpCodes.Ldfld,Field(Note,"isSlideMine")),Instruction.Create(OpCodes.Brtrue,color),Instruction.Create(OpCodes.Br,normal),
            head,Instruction.Create(OpCodes.Ldfld,Field(Note,"isMine")),Instruction.Create(OpCodes.Brfalse,normal),
            color,Instruction.Create(OpCodes.Ldc_I4,107),Instruction.Create(OpCodes.Ldc_I4,255),Instruction.Create(OpCodes.Call,argb),Instruction.Create(OpCodes.Starg,helper.Parameters[1]),
            normal,Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Callvirt,setter),Instruction.Create(OpCodes.Ret) }) helper.Body.GetILProcessor().Append(instruction);
        foreach (Instruction instruction in draw.Body.Instructions.Where(i => i.Offset > firstNote.Offset && i.Offset < lastNote.Offset && i.Operand == setter).ToArray())
        {
            // Both sides of conditional colors can branch directly to the
            // original setter. They must also load the new helper arguments.
            Instruction mineArgument = Instruction.Create(OpCodes.Ldloc,note);
            RedirectBranches(draw,instruction,mineArgument);
            InsertBefore(draw,instruction,new[] {mineArgument,Instruction.Create(instruction.Offset >= pathOffset ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0)});
            instruction.OpCode = OpCodes.Call;
            instruction.Operand = helper;
        }
    }

    private static void PatchSettings(ModuleDefinition preview)
    {
        TypeDefinition setting = Type("EditorSetting"), request = Type("EditRequestjson"), panel = Type("EditorSettingPanel");
        TypeDefinition options = preview.Types.Single(t => t.Name == "MajdataEditorOptions");
        FieldDefinition current = Field(Type("MainWindow"),"editorSetting");
        FieldDefinition fills = Flag(setting,"videoFillsWindow"), only = Flag(setting,"videoOnlyWhenRecording"), sensors = Flag(setting,"showSensors"), light = Flag(setting,"lightSensors"), mines = Flag(setting,"avoidMines"), small = Flag(setting,"smallFirework"), green = Flag(setting,"greenOutside");
        FieldDefinition outside = AddField(setting,"backgroundCoverOutside",Module.TypeSystem.Single);
        // The export window keeps its last choice in these two.
        FieldDefinition height = AddField(setting,"exportHeight",Module.TypeSystem.Int32), rate = AddField(setting,"exportRate",Module.TypeSystem.Int32);
        Flag(request,fills.Name);
        Flag(request,only.Name);
        Flag(request,sensors.Name);
        Flag(request,light.Name);
        Flag(request,mines.Name);
        Flag(request,small.Name);
        Flag(request,green.Name);
        foreach (FieldDefinition field in new[] {outside,height,rate}) AddField(request,field.Name,field.FieldType);
        // Set before the base constructor call, like the other defaults, so old settings files keep it.
        MethodDefinition constructor = setting.Methods.Single(m => m.IsConstructor);
        InsertBefore(constructor,constructor.Body.Instructions[0],new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldc_R4,0.6f),Instruction.Create(OpCodes.Stfld,outside),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldc_I4,60),Instruction.Create(OpCodes.Stfld,rate),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldc_I4_1),Instruction.Create(OpCodes.Stfld,light),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldc_I4_1),Instruction.Create(OpCodes.Stfld,mines) });

        MethodDefinition load = Method(panel,"Window_Loaded");
        BeforeReturns(load,() => new[] {
            Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,fills),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,outside),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,green),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,only),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,sensors),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,light),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,mines),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,small),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"Load"))) });
        MethodDefinition save = Method(panel,"Save_Button_Click");
        Instruction write = save.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "SaveEditorSetting");
        InsertBefore(save,write.Previous,new[] {
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"VideoFillsWindow"))),Instruction.Create(OpCodes.Stfld,fills),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"GreenOutside"))),Instruction.Create(OpCodes.Stfld,green),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"VideoOnlyWhenRecording"))),Instruction.Create(OpCodes.Stfld,only),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"ShowSensors"))),Instruction.Create(OpCodes.Stfld,sensors),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"LightSensors"))),Instruction.Create(OpCodes.Stfld,light),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"AvoidMines"))),Instruction.Create(OpCodes.Stfld,mines),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"SmallFirework"))),Instruction.Create(OpCodes.Stfld,small),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldarg_0),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,outside),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(options,"BackgroundCoverOutside"))),Instruction.Create(OpCodes.Stfld,outside) });

        MethodDefinition send = AllTypes().SelectMany(t => t.Methods).Single(m => m.Name == "<sendRequestRun>b__0");
        FieldReference body = (FieldReference)send.Body.Instructions.First(i => i.Operand is FieldReference && ((FieldReference)i.Operand).Name == "request").Operand;
        FieldReference window = (FieldReference)send.Body.Instructions.First(i => i.Operand is FieldReference && ((FieldReference)i.Operand).Name == "<>4__this").Operand;
        BeforeReturns(send,() => new[] {fills,outside,green,only,sensors,light,mines,small,height,rate}.SelectMany(field => new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,body),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,window),Instruction.Create(OpCodes.Ldfld,current),Instruction.Create(OpCodes.Ldfld,field),
            Instruction.Create(OpCodes.Stfld,Field(request,field.Name)) }).ToArray());
    }

    // Asks for the part to export instead of only telling where the video goes.
    private static void PatchExport(ModuleDefinition preview)
    {
        TypeDefinition window = Type("MainWindow"), range = preview.Types.Single(t => t.Name == "MajdataExportRange"), request = Type("EditRequestjson");
        MethodDefinition click = Method(window,"Menu_ExportRender_Click");
        Instruction export = click.Body.Instructions[0];
        BeforeReturns(click,() => new[] {Instruction.Create(OpCodes.Call,Module.ImportReference(Method(range,"Reset")))});
        InsertBefore(click,export,new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(range,"Ask"))),Instruction.Create(OpCodes.Brtrue,export),Instruction.Create(OpCodes.Ret) });
        MethodDefinition play = Method(window,"TogglePlay");
        Instruction told = play.Body.Instructions.Single(i => "AskRender".Equals(i.Operand)), next = told;
        while (next.OpCode != OpCodes.Pop) next = next.Next;
        for (; told != next; told = told.Next) { told.OpCode = OpCodes.Nop; told.Operand = null; }
        next.OpCode = OpCodes.Nop;
        // The editor stood still until the sound was mixed. Now a window shows that, and can cancel the export.
        Instruction wait = play.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "Wait"), mixed = wait.Next;
        wait.OpCode = OpCodes.Ldarg_0;
        wait.Operand = null;
        InsertBefore(play,mixed,new[] {
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataExportProgress"),"Mix"))),
            Instruction.Create(OpCodes.Brtrue,mixed),Instruction.Create(OpCodes.Leave,play.Body.Instructions.Last()) });

        MethodDefinition send = AllTypes().SelectMany(t => t.Methods).Single(m => m.Name == "<sendRequestRun>b__0");
        FieldReference body = (FieldReference)send.Body.Instructions.First(i => i.Operand is FieldReference && ((FieldReference)i.Operand).Name == "request").Operand;
        FieldDefinition end = AddField(request,"exportEnd",Module.TypeSystem.Single);
        BeforeReturns(send,() => new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,body),Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,body),
            Instruction.Create(OpCodes.Ldfld,Field(request,"startTime")),Instruction.Create(OpCodes.Ldsfld,Module.ImportReference(Field(range,"From"))),Instruction.Create(OpCodes.Add),Instruction.Create(OpCodes.Stfld,Field(request,"startTime")),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,body),Instruction.Create(OpCodes.Ldsfld,Module.ImportReference(Field(range,"To"))),Instruction.Create(OpCodes.Stfld,end) });
    }

    private static void PatchMineCheck(ModuleDefinition preview)
    {
        TypeDefinition check = preview.Types.Single(t => t.Name == "MajdataMineCheck");
        foreach (string name in new[] {"multNoteDetect","slideDetect"})
        {
            MethodDefinition detect = Method(Type("MuriCheck"),name);
            Instruction notes = detect.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "getNotes");
            InsertBefore(detect,notes.Next,new[] {
                Instruction.Create(OpCodes.Call,Module.ImportReference(Method(check,"WithoutMines"))),Instruction.Create(OpCodes.Castclass,((MethodReference)notes.Operand).ReturnType) });
            Instruction sort = detect.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "Sort");
            sort.OpCode = OpCodes.Call;
            sort.Operand = Module.ImportReference(Method(check,"Sort"));
        }
        // The last use of isOpIncluded adds the sound for ALL PERFECT.
        MethodDefinition sounds = Method(Type("MainWindow"),"generateSoundEffectList");
        InsertBefore(sounds,sounds.Body.Instructions.Last(i => i.OpCode == OpCodes.Ldarg_2).Next,new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(check,"AllPerfect"))) });
    }

    // The mixing at the end of renderSoundEffect, from the header of the file to its writing.
    private static void PatchExportSound(ModuleDefinition preview)
    {
        MethodDefinition render = Method(Type("MainWindow"),"renderSoundEffect");
        Instruction header = render.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "CreateWaveFileHeader");
        Instruction write = render.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "WriteAllBytes");
        Instruction[] raws = render.Body.Instructions.Where(i => i.Offset < write.Offset && i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "get_Raw").ToArray();
        // Before the header the music is read for its length. After it come the start sound, twice, and the music again.
        Instruction[] after = raws.Where(i => i.Offset > header.Offset).ToArray();
        VariableDefinition[] volumes = render.Body.Instructions.Where(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "BASS_ChannelGetAttribute").Select(i => (VariableDefinition)i.Previous.Operand).ToArray();
        string[] streams = render.Body.Instructions.Where(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "BASS_ChannelGetAttribute").Select(i => ((FieldReference)i.Previous.Previous.Previous.Operand).Name).ToArray();
        if (after.Length != 3 || string.Join(",",streams) != "bgmStream,answerStream,judgeStream,breakStream,breakSlideStream,slideStream,judgeExStream,touchStream,hanabiStream") throw new InvalidOperationException("Unexpected export sound.");
        Instruction silence = raws.Last(i => i.Offset < header.Offset);
        VariableDefinition lead = (VariableDefinition)render.Body.Instructions.First(i => i.Offset > silence.Offset && i.OpCode.Name.StartsWith("ldloc")).Operand;
        MethodReference raw = (MethodReference)after[0].Operand;
        Instruction count = render.Body.Instructions.Single(i => i.OpCode.Name.StartsWith("blt") && i.Next.Offset > after[2].Offset && i.Next.Offset < write.Offset).Previous;
        FieldReference tracks = (FieldReference)render.Body.Instructions.First(i => i.Offset > after[2].Offset && i.OpCode == OpCodes.Ldfld).Operand;
        FieldReference folder = (FieldReference)render.Body.Instructions.Last(i => i.Offset < write.Offset && i.OpCode == OpCodes.Ldsfld).Operand;
        List<Instruction> call = new List<Instruction> {
            Instruction.Create(OpCodes.Ldloc,lead),
            Instruction.Create(OpCodes.Ldloc,(VariableDefinition)after[0].Previous.Operand),Instruction.Create(OpCodes.Callvirt,raw),
            Instruction.Create(OpCodes.Ldloc,(VariableDefinition)after[2].Previous.Operand),Instruction.Create(OpCodes.Callvirt,raw),
            Instruction.Create(OpCodes.Ldloc,(VariableDefinition)count.Operand),
            Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Ldfld,tracks) };
        call.AddRange(new[] {"bgm","answer","judge","judgeEx","hanabi","touch","slide","break","breakSlide"}.Select(name => Instruction.Create(OpCodes.Ldloc,volumes[Array.IndexOf(streams,name + "Stream")])));
        call.Add(Instruction.Create(OpCodes.Ldsfld,folder));
        call.Add(Instruction.Create(OpCodes.Call,Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataExportSound"),"Write"))));
        foreach (ExceptionHandler handler in render.Body.ExceptionHandlers.Where(h => h.TryStart.Offset > header.Offset && h.TryStart.Offset < write.Offset).ToArray()) render.Body.ExceptionHandlers.Remove(handler);
        Instruction rest = write.Next;
        while (header.Next != rest) render.Body.Instructions.Remove(header.Next);
        InsertBefore(render,rest,call);

        // The loop after the last early return copies a hit sound sample by sample.
        MethodDefinition place = Type("MainWindow").Methods.Single(m => m.Name.Contains("g__sampleWrite|"));
        Instruction loop = place.Body.Instructions.First(i => i.OpCode == OpCodes.Ldc_I4_0 && i.Next.OpCode == OpCodes.Stloc_1), end = place.Body.Instructions.Last();
        MethodReference item = (MethodReference)place.Body.Instructions.First(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "get_Item").Operand;
        while (loop.Next != end) place.Body.Instructions.Remove(loop.Next);
        // The early returns jump to the loop, so its first instruction stays.
        loop.OpCode = OpCodes.Ldarg_2;
        InsertBefore(place,end,new[] {
            Instruction.Create(OpCodes.Ldfld,tracks),Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Callvirt,item),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldloc_0),Instruction.Create(OpCodes.Callvirt,raw),
            Instruction.Create(OpCodes.Call,Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataExportSound"),"Place"))) });
    }

    private static void PatchTiming(ModuleDefinition preview)
    {
        TypeDefinition window = Type("MainWindow");
        // Without BASS_STREAM_PRESCAN, jumps in an .mp3 file land up to tens of milliseconds away.
        MethodDefinition open = Method(window,"initFromFile");
        open.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldc_I4 && (int)i.Operand == 0x200000).Operand = 0x220000;
        // Skip the 44100Hz warning: it compares the rate and then jumps over the message.
        Instruction rate = open.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldc_I4 && (int)i.Operand == 44100);
        rate.Next.OpCode = OpCodes.Br;
        rate.OpCode = OpCodes.Pop;
        rate.Operand = null;

        // Read the clock together with the music position, once the music moves. The other modes use a planned start time.
        MethodReference clock = Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataEditorHooks"),"MusicClock"));
        MethodDefinition send = AllTypes().SelectMany(t => t.Methods).Single(m => m.Name == "<sendRequestRun>b__0");
        FieldReference request = (FieldReference)send.Body.Instructions.First(i => i.Operand is FieldReference && ((FieldReference)i.Operand).Name == "request").Operand;
        FieldReference startAt = (FieldReference)send.Body.Instructions.First(i => i.OpCode == OpCodes.Ldflda).Operand;
        FieldReference owner = (FieldReference)send.Body.Instructions.First(i => i.Operand is FieldReference && ((FieldReference)i.Operand).Name == "<>4__this").Operand;
        Instruction first = send.Body.Instructions[0];
        InsertBefore(send,first,new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,request),Instruction.Create(OpCodes.Ldfld,Field(Type("EditRequestjson"),"control")),Instruction.Create(OpCodes.Brtrue,first),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,owner),Instruction.Create(OpCodes.Call,clock),Instruction.Create(OpCodes.Stfld,startAt) });
        MethodDefinition resume = Method(window,"sendRequestContinue");
        InsertBefore(resume,resume.Body.Instructions[0],new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,clock),Instruction.Create(OpCodes.Starg,resume.Parameters[0])});
    }

    private static void PatchUpdates(ModuleDefinition preview)
    {
        TypeDefinition window = Type("MainWindow");
        Method(window,"CheckUpdate").Body.Instructions.Single(i => i.OpCode == OpCodes.Ldstr && ((string)i.Operand).Contains("api.github.com")).Operand = "https://api.github.com/repos/kioesac/maidit-k/releases/latest";
        // Yes installs the new version instead of opening its page.
        MethodDefinition answer = window.Methods.Single(m => m.Name.Contains("requestHandler"));
        Instruction open = answer.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).FullName.Contains("Process::Start("));
        InsertBefore(answer,open,new[] {Instruction.Create(OpCodes.Ldarg_0)});
        open.Operand = Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataUpdater"),"Start"));
        // A failed check kept the lock, so every later check did nothing.
        MethodDefinition check = Method(window,"CheckUpdate");
        InsertBefore(check,check.Body.ExceptionHandlers.Single().HandlerStart.Next,new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldc_I4_0),Instruction.Create(OpCodes.Stfld,Field(window,"UpdateCheckLock"))});
        // The assembly keeps its 4.3.1 identity for its resources, so the release version is set here.
        MethodDefinition constructor = Method(window,".cctor");
        Instruction store = constructor.Body.Instructions.First(i => i.OpCode == OpCodes.Stsfld);
        while (constructor.Body.Instructions[0] != store) constructor.Body.Instructions.RemoveAt(0);
        constructor.Body.Instructions.Insert(0,Instruction.Create(OpCodes.Ldstr,"v" + Version));
    }

    private static void PatchHooks(ModuleDefinition preview)
    {
        TypeDefinition window = Type("MainWindow"), setting = Type("EditorSetting"), hooks = preview.Types.Single(t => t.Name == "MajdataEditorHooks");
        MethodDefinition constructor = setting.Methods.Single(m => m.IsConstructor);
        InsertBefore(constructor,constructor.Body.Instructions[0],new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldstr,"Ctrl+M"),Instruction.Create(OpCodes.Stfld,AddField(setting,"MineKey",Module.TypeSystem.String)) });
        MethodDefinition loaded = Method(window,"Window_Loaded");
        Instruction settings = loaded.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "ReadEditorSetting");
        InsertBefore(loaded,settings.Next,new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(hooks,"Loaded")))});
        // Moving the music also moves the viewer, which no longer has to be stopped first.
        MethodDefinition move = Method(window,"SetBgmPosition");
        Instruction jump = move.Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "sendRequestStop").Next.Next;
        while (move.Body.Instructions[0] != jump) move.Body.Instructions.RemoveAt(0);
        BeforeReturns(move,() => new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(hooks,"Moved")))});
        FieldDefinition box = Field(window,"FumenContent");
        foreach (string[] read in new[] { new[] {"GetRawFumenText","RawText"}, new[] {"GetRawFumenPosition","CaretIndex"} })
        {
            MethodDefinition old = Method(window,read[0]);
            old.Body = new MethodBody(old);
            foreach (Instruction i in new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,box),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(hooks,read[1]))),Instruction.Create(OpCodes.Ret)}) old.Body.Instructions.Add(i);
        }
        MethodDefinition scan = Method(Type("SimaiProcess"),"Serialize");
        TypeDefinition last = preview.Types.Single(t => t.Name == "MajdataLastChart");
        Func<Instruction[]> lists = () => new[] {
            Instruction.Create(OpCodes.Ldsfld,Field(scan.DeclaringType,"first")),Instruction.Create(OpCodes.Ldsfld,Field(scan.DeclaringType,"notelist")),Instruction.Create(OpCodes.Ldsfld,Field(scan.DeclaringType,"timinglist")) };
        // "if (i - 1 < position) requestedTime = time", the only place that uses the position.
        Instruction compared = scan.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldarg_1), place = compared.Previous.Previous.Previous.Previous, time = compared.Next.Next;
        if (place.OpCode != OpCodes.Ldloc_S || time.OpCode != OpCodes.Ldloc_S) throw new InvalidOperationException("Unexpected chart reading.");
        InsertBefore(scan,place.Next,new[] {
            Instruction.Create(OpCodes.Dup),Instruction.Create(OpCodes.Ldloc,(VariableDefinition)time.Operand),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(last,"Mark"))) });
        Instruction listed = scan.Body.Instructions.Single(i => i.OpCode == OpCodes.Stsfld && ((FieldReference)i.Operand).Name == "timinglist");
        InsertBefore(scan,listed.Next,new[] {Instruction.Create(OpCodes.Ldarg_0)}.Concat(lists()).Append(Instruction.Create(OpCodes.Call,Module.ImportReference(Method(last,"Read")))));
        VariableDefinition known = new VariableDefinition(Module.TypeSystem.Double);
        scan.Body.Variables.Add(known);
        Instruction reading = scan.Body.Instructions[0];
        InsertBefore(scan,reading,new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldarg_1)}.Concat(lists()).Concat(new[] {
            Instruction.Create(OpCodes.Ldloca,known),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(last,"Known"))),
            Instruction.Create(OpCodes.Brfalse,reading),Instruction.Create(OpCodes.Ldloc,known),Instruction.Create(OpCodes.Ret) }));
        MethodDefinition selected = Method(window,"FumenContent_SelectionChanged");
        Instruction label = selected.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "NoteNowText"), counted = selected.Body.Instructions.First(i => i.OpCode == OpCodes.Stloc_1);
        while (label.Next != counted) selected.Body.Instructions.Remove(label.Next);
        InsertBefore(selected,counted,new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,box),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(hooks,"CaretLine")))});
        MethodDefinition post = Method(Type("WebControl"),"RequestPOST");
        InsertBefore(post,post.Body.Instructions[0],new[] {Instruction.Create(OpCodes.Call,Module.ImportReference(Method(hooks,"BeforeRequest")))});
    }

    private static void PatchTexts(ModuleDefinition preview)
    {
        TypeDefinition texts = preview.Types.Single(t => t.Name == "MajdataText");
        MethodReference get = Module.ImportReference(Method(texts,"Get"));
        Dictionary<string,string> chinese = new Dictionary<string,string> {
            {"发生错误","UnhandledErrorTitle"}, {"在maidata.txt第","ReadErrorBeforeLine"}, {"行:\n","ReadErrorAfterLine"}, {"读取谱面时出现错误","ReadErrorTitle"},
            {"mp3/ogg解码失败。\nMP3/OGG Decode fail.\n","DecodeFailed"}, {"图片|*.png;*.jpg","ImageFilter"},
            {"无理检测暂时不支持dx谱面！ / dx map not support now","DxNotSupported"}, {"警告","Warning"},
            {"正在以软件渲染模式运行\nソフトウェア・レンダリング・モードで動作\nBooting as software rendering mode.","SoftwareRendering"} };
        string[] updates = { "NewVersionDetected","NoNewVersion","AutoUpdateCheckTip","RequestFail" };
        List<string> found = new List<string>();
        foreach (MethodDefinition method in AllTypes().SelectMany(t => t.Methods).Where(m => m.HasBody))
            foreach (Instruction instruction in method.Body.Instructions.ToArray())
            {
                string text = instruction.Operand as string, key;
                if (text != null && chinese.TryGetValue(text.Replace("\r",""),out key))
                {
                    instruction.Operand = key;
                    method.Body.GetILProcessor().InsertAfter(instruction,Instruction.Create(OpCodes.Call,get));
                    found.Add(key);
                }
                else if (updates.Contains(text))
                {
                    // The original texts speak of Majdata. Their lookup also takes a file name and a flag.
                    Instruction lookup = instruction.Next.Next.Next;
                    if (((MethodReference)lookup.Operand).Name != "GetLocalizedString" || ((MethodReference)lookup.Operand).HasThis) throw new InvalidOperationException("Unexpected text lookup.");
                    foreach (Instruction extra in new[] {instruction.Next,instruction.Next.Next}) { extra.OpCode = OpCodes.Nop; extra.Operand = null; }
                    lookup.Operand = get;
                    found.Add(text);
                }
                else if (text == " 行")
                {
                    instruction.OpCode = OpCodes.Nop;
                    instruction.Operand = null;
                    instruction.Next.Operand = Module.ImportReference(Method(texts,"CursorLine"));
                    found.Add(text);
                }
                MethodReference called = instruction.Operand as MethodReference;
                if (called != null && called.Name == "set_Culture")
                    method.Body.GetILProcessor().InsertAfter(instruction,Instruction.Create(OpCodes.Call,Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataEditorHooks"),"LanguageChanged"))));
            }
        if (found.Distinct().Count() != chinese.Count + updates.Length + 1) throw new InvalidOperationException("Some messages were not found: " + string.Join(",",found));
        MethodDefinition sounds = Method(Type("SoundSetting"),"SoundSettingWindow_Loaded");
        InsertBefore(sounds,sounds.Body.Instructions[0],new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Module.ImportReference(texts.Methods.Single(m => m.Name == "Translate" && m.IsPublic))) });
    }

    // Slides that start on a touch area. The editor already reads them, apart from what follows here.
    private static void PatchTouchSlides(ModuleDefinition preview, MethodDefinition sound, Instruction head)
    {
        TypeDefinition paths = preview.Types.Single(t => t.Name == "MajdataSlidePath");
        // The slides after a * forgot the area and kept only the number.
        MethodDefinition sameHead = Method(Type("SimaiTimingPoint"),"getSameHeadSlide");
        Instruction number = sameHead.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldflda && ((FieldReference)i.Operand).Name == "startPosition");
        number.Next.OpCode = OpCodes.Nop;
        number.Next.Operand = null;
        number.OpCode = OpCodes.Call;
        number.Operand = Module.ImportReference(Method(paths,"StartText"));
        MethodDefinition mirror = Method(Type("Mirror"),"NoteMirrorPart");
        VariableDefinition original = new VariableDefinition(Module.TypeSystem.String);
        mirror.Body.Variables.Add(original);
        BeforeReturns(mirror,() => new[] {
            Instruction.Create(OpCodes.Ldloc,original),Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Call,Module.ImportReference(Method(paths,"FixMirror"))) });
        InsertBefore(mirror,mirror.Body.Instructions[0],new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Stloc,original)});
        // The start sounds like a touch.
        VariableDefinition note = sound.Body.Variables.Single(v => v.VariableType.FullName == Note.FullName);
        Instruction[] judges = sound.Body.Instructions.SkipWhile(i => i != head).Where(i => i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).Name.StartsWith("hasJudge")).Take(3).ToArray();
        if (string.Join(",",judges.Select(i => ((FieldReference)i.Operand).Name)) != "hasJudgeBreak,hasJudgeEx,hasJudge") throw new InvalidOperationException("Unexpected slide sounds.");
        foreach (Instruction judge in judges.Skip(1))
        {
            InsertBefore(sound,judge,new[] {Instruction.Create(OpCodes.Ldloc,note),Instruction.Create(OpCodes.Ldstr,((FieldReference)judge.Operand).Name)});
            judge.OpCode = OpCodes.Call;
            judge.Operand = Module.ImportReference(Method(preview.Types.Single(t => t.Name == "MajdataEditorHooks"),"StartSound"));
        }
    }

    private static void PatchEditor(string filename, ModuleDefinition preview)
    {
        MethodDefinition title = Type("MainWindow").Methods.Single(m => m.Name == "GetWindowsTitleString" && m.Parameters.Count == 0);
        title.Body.Instructions.Clear();
        title.Body.GetILProcessor().Append(Instruction.Create(OpCodes.Ldstr,"maidit-k v" + Version));
        title.Body.GetILProcessor().Append(Instruction.Create(OpCodes.Ret));
        foreach (CustomAttribute attribute in Module.Assembly.CustomAttributes)
        {
            string value;
            switch (attribute.AttributeType.Name)
            {
                case "AssemblyTitleAttribute": case "AssemblyProductAttribute": value = "maidit-k"; break;
                case "AssemblyFileVersionAttribute": value = Version + ".0"; break;
                case "AssemblyInformationalVersionAttribute": value = Version; break;
                default: continue;
            }
            attribute.ConstructorArguments[0] = new CustomAttributeArgument(Module.TypeSystem.String,value);
        }
        Note = Type("SimaiNote");
        FieldDefinition mine = Flag(Note, "isMine");
        FieldDefinition slideMine = Flag(Note, "isSlideMine");
        TypeDefinition timing = Type("SimaiTimingPoint");
        MethodDefinition original = Method(timing, "getSingleNote");
        original.Name = "getSingleNoteWithoutMine";
        MethodDefinition wrapper = new MethodDefinition("getSingleNote", original.Attributes, Note);
        wrapper.Parameters.Add(new ParameterDefinition("noteText", ParameterAttributes.None, Module.TypeSystem.String));
        timing.Methods.Add(wrapper);
        foreach (MethodDefinition caller in AllTypes().SelectMany(t => t.Methods).Where(m => m.HasBody && m != wrapper))
            foreach (Instruction instruction in caller.Body.Instructions)
                if (instruction.Operand == original) instruction.Operand = wrapper;

        VariableDefinition parsed = new VariableDefinition(Note);
        VariableDefinition firstSlide = new VariableDefinition(Module.TypeSystem.Int32);
        VariableDefinition mineIndex = new VariableDefinition(Module.TypeSystem.Int32);
        wrapper.Body.Variables.Add(parsed);
        wrapper.Body.Variables.Add(firstSlide);
        wrapper.Body.Variables.Add(mineIndex);
        wrapper.Body.InitLocals = true;
        ILProcessor il = wrapper.Body.GetILProcessor();
        MethodReference replace = StringMethod("Replace", Module.TypeSystem.String, Module.TypeSystem.String, Module.TypeSystem.String);
        MethodReference index = StringMethod("IndexOf", Module.TypeSystem.Int32, Module.TypeSystem.Char);
        MethodReference first = StringMethod("IndexOfAny", Module.TypeSystem.Int32, new ArrayType(Module.TypeSystem.Char));
        MethodReference chars = StringMethod("ToCharArray", new ArrayType(Module.TypeSystem.Char));
        MethodReference substring = StringMethod("Substring", Module.TypeSystem.String, Module.TypeSystem.Int32);
        MethodReference contains = StringMethod("Contains", Module.TypeSystem.Boolean, Module.TypeSystem.String);
        Instruction noHeadMine = Instruction.Create(OpCodes.Nop);
        Instruction setHeadMine = Instruction.Create(OpCodes.Nop);
        Instruction finish = Instruction.Create(OpCodes.Nop);
        foreach (Instruction instruction in new[] {
            Instruction.Create(OpCodes.Ldarg_0), Instruction.Create(OpCodes.Ldarg_1),
            Instruction.Create(OpCodes.Ldstr,"m"), Instruction.Create(OpCodes.Ldstr,""), Instruction.Create(OpCodes.Callvirt,replace),
            Instruction.Create(OpCodes.Call,original), Instruction.Create(OpCodes.Stloc,parsed),
            Instruction.Create(OpCodes.Ldarg_1), Instruction.Create(OpCodes.Ldc_I4,(int)'m'), Instruction.Create(OpCodes.Callvirt,index), Instruction.Create(OpCodes.Stloc,mineIndex),
            Instruction.Create(OpCodes.Ldloc,mineIndex), Instruction.Create(OpCodes.Ldc_I4_0), Instruction.Create(OpCodes.Blt,finish),
            Instruction.Create(OpCodes.Ldarg_1), Instruction.Create(OpCodes.Ldstr,"-^v<>Vpqszw"), Instruction.Create(OpCodes.Callvirt,chars),
            Instruction.Create(OpCodes.Callvirt,first), Instruction.Create(OpCodes.Stloc,firstSlide),
            Instruction.Create(OpCodes.Ldloc,firstSlide), Instruction.Create(OpCodes.Ldc_I4_0), Instruction.Create(OpCodes.Blt,setHeadMine),
            Instruction.Create(OpCodes.Ldloc,mineIndex), Instruction.Create(OpCodes.Ldloc,firstSlide), Instruction.Create(OpCodes.Bge,noHeadMine),
            setHeadMine, Instruction.Create(OpCodes.Ldloc,parsed), Instruction.Create(OpCodes.Ldc_I4_1), Instruction.Create(OpCodes.Stfld,mine),
            noHeadMine, Instruction.Create(OpCodes.Ldloc,firstSlide), Instruction.Create(OpCodes.Ldc_I4_0), Instruction.Create(OpCodes.Blt,finish),
            Instruction.Create(OpCodes.Ldloc,parsed), Instruction.Create(OpCodes.Ldarg_1), Instruction.Create(OpCodes.Ldloc,firstSlide),
            Instruction.Create(OpCodes.Callvirt,substring), Instruction.Create(OpCodes.Ldstr,"m"), Instruction.Create(OpCodes.Callvirt,contains), Instruction.Create(OpCodes.Stfld,slideMine),
            finish }) il.Append(instruction);
        // A mine is never a break: b has no effect on it.
        foreach (string[] flags in new[] { new[] {"isBreak","isMine"}, new[] {"isSlideBreak","isSlideMine"} })
            foreach (Instruction instruction in new[] {
                Instruction.Create(OpCodes.Ldloc,parsed),
                Instruction.Create(OpCodes.Ldloc,parsed), Instruction.Create(OpCodes.Ldfld,Field(Note,flags[0])),
                Instruction.Create(OpCodes.Ldloc,parsed), Instruction.Create(OpCodes.Ldfld,Field(Note,flags[1])), Instruction.Create(OpCodes.Ldc_I4_0), Instruction.Create(OpCodes.Ceq),
                Instruction.Create(OpCodes.And), Instruction.Create(OpCodes.Stfld,Field(Note,flags[0])) }) il.Append(instruction);
        il.Append(Instruction.Create(OpCodes.Ldloc,parsed));
        il.Append(Instruction.Create(OpCodes.Ret));

        // Keep answer ticks for mines; omit tap/touch/break hit sounds.
        MethodDefinition sound = Method(Type("MainWindow"), "generateSoundEffectList");
        Instruction typeRead = sound.Body.Instructions.First(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "noteType");
        Instruction noteLoad = typeRead.Previous;
        Instruction nextNote = sound.Body.Instructions.Last(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "MoveNext" && ((MethodReference)i.Operand).DeclaringType.FullName.Contains("SimaiNote")).Previous;
        FieldReference answer = (FieldReference)sound.Body.Instructions.First(i => i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).Name == "hasAnswer").Operand;
        Instruction goOriginal = Instruction.Create(OpCodes.Nop);
        VariableDefinition soundNote = sound.Body.Variables.Single(v => v.VariableType.FullName == Note.FullName);
        VariableDefinition soundTiming = sound.Body.Variables.First(v => v.VariableType.Name == "SoundEffectTiming");
        MethodDefinition addAnswer = AddMineAnswerMethod();
        Instruction endAnswer = Instruction.Create(OpCodes.Ldloc,soundNote);
        Instruction maybeHold = Instruction.Create(OpCodes.Ldloc,soundNote);
        FieldReference groupField = (FieldReference)sound.Body.Instructions.First(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "noteGroup").Operand;
        VariableDefinition groupLocal = sound.Body.Variables.Single(v => v.VariableType.FullName == groupField.DeclaringType.FullName);
        InsertBefore(sound, noteLoad, new[] {
            Instruction.Create(OpCodes.Ldloc,soundNote), Instruction.Create(OpCodes.Ldfld,mine), Instruction.Create(OpCodes.Brfalse,goOriginal),
            Instruction.Create(OpCodes.Ldloc,soundTiming), Instruction.Create(OpCodes.Ldc_I4_1), Instruction.Create(OpCodes.Stfld,Module.ImportReference(answer)),
            Instruction.Create(OpCodes.Ldloc,soundNote), Instruction.Create(OpCodes.Ldfld,Field(Note,"noteType")), Instruction.Create(OpCodes.Ldc_I4_1),
            Instruction.Create(OpCodes.Bne_Un,maybeHold),Instruction.Create(OpCodes.Br,goOriginal),
            maybeHold,Instruction.Create(OpCodes.Ldfld,Field(Note,"noteType")),Instruction.Create(OpCodes.Ldc_I4_2),Instruction.Create(OpCodes.Beq,endAnswer),
            Instruction.Create(OpCodes.Ldloc,soundNote),Instruction.Create(OpCodes.Ldfld,Field(Note,"noteType")),Instruction.Create(OpCodes.Ldc_I4_4),Instruction.Create(OpCodes.Bne_Un,nextNote),
            endAnswer,Instruction.Create(OpCodes.Ldfld,Field(Note,"holdTime")),Instruction.Create(OpCodes.Ldc_R8,0.0),Instruction.Create(OpCodes.Ble_Un,nextNote),
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldloc,groupLocal),Instruction.Create(OpCodes.Ldfld,groupField),Instruction.Create(OpCodes.Ldfld,Field(timing,"time")),
            Instruction.Create(OpCodes.Ldloc,soundNote),Instruction.Create(OpCodes.Ldfld,Field(Note,"holdTime")),Instruction.Create(OpCodes.Add),Instruction.Create(OpCodes.Call,addAnswer),Instruction.Create(OpCodes.Br,nextNote),
            // Mine star heads can still precede an ordinary slide path.
            goOriginal });
        // For slides, suppress the head and path sounds independently.
        Instruction slideHeadRead = sound.Body.Instructions.First(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "isSlideNoHead");
        Instruction pathStart = (Instruction)slideHeadRead.Next.Operand;
        Instruction pathGuard = Instruction.Create(OpCodes.Ldloc,soundNote);
        RedirectBranches(sound,pathStart,pathGuard);
        InsertBefore(sound,pathStart,new[] { pathGuard, Instruction.Create(OpCodes.Ldfld,slideMine), Instruction.Create(OpCodes.Brtrue,nextNote) });
        InsertBefore(sound,slideHeadRead.Previous,new[] {
            Instruction.Create(OpCodes.Ldloc,soundNote), Instruction.Create(OpCodes.Ldfld,mine), Instruction.Create(OpCodes.Brtrue,pathGuard) });

        PatchWaveform(preview);
        PatchTouchSlides(preview,sound,slideHeadRead);
        PatchSettings(preview);
        PatchExport(preview);
        PatchExportSound(preview);
        PatchMineCheck(preview);
        PatchTiming(preview);
        PatchUpdates(preview);
        PatchHooks(preview);
        PatchTexts(preview);
        ExpandBranches();
        Module.Write(filename);
    }

    private static MethodReference Hook(ModuleDefinition runtime, string name, string type = "MajdataMineRuntime")
    {
        return Module.ImportReference(runtime.Types.Single(t => t.Name == type).Methods.Single(m => m.Name == name));
    }

    private static void PatchViewer(string filename, ModuleDefinition runtime)
    {
        Note = Type("SimaiNote");
        Flag(Note,"isMine");
        Flag(Note,"isSlideMine");
        TypeDefinition loader = Type("JsonDataLoader");
        MethodDefinition load = Method(loader,"LoadJson");
        VariableDefinition parsed = load.Body.Variables.Single(v => v.VariableType.Name == "SimaiNote");
        load.Body.Instructions.Single(i => i.Operand as string == "在第").Operand = "Line ";
        Instruction found = load.Body.Instructions.Single(i => i.Operand as string == "行发现问题：\n"), why = found.Next.Next;
        if (why.Operand is not MethodReference { Name: "get_Message" }) throw new InvalidOperationException("Unexpected chart error message.");
        found.Operand = ": ";
        why.OpCode = OpCodes.Call;
        why.Operand = Hook(runtime,"Problem");
        foreach (string dropType in new[] { "TapDrop", "HoldDrop", "TouchDrop", "TouchHoldDrop" })
        {
            VariableDefinition local = load.Body.Variables.Single(v => v.VariableType.Name == dropType);
            Instruction lastAssignment = load.Body.Instructions.Last(i => i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).DeclaringType.Name == dropType);
            InsertBefore(load,lastAssignment.Next,new[] {
                Instruction.Create(OpCodes.Ldloc,local),Instruction.Create(OpCodes.Ldloc,parsed),Instruction.Create(OpCodes.Call,Hook(runtime,"Configure")) });
        }
        // Mines do not create the normal yellow connector between simultaneous notes.
        MethodDefinition eachLine = AllTypes().SelectMany(t => t.Methods).Single(m => m.Name.Contains("<LoadJson>b__") && m.HasBody && m.Body.Instructions.Count(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "noteType") == 2);
        Instruction eachFirst = eachLine.Body.Instructions[0];
        InsertBefore(eachLine,eachFirst,new[] {
            Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Ldfld,Field(Note,"isMine")),Instruction.Create(OpCodes.Brfalse,eachFirst),Instruction.Create(OpCodes.Ldc_I4_0),Instruction.Create(OpCodes.Ret) });
        // Neither do slides that start on a touch area, like touches.
        Instruction eachMine = eachLine.Body.Instructions[0];
        InsertBefore(eachLine,eachMine,new[] {
            Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Ldfld,Field(Note,"touchArea")),Instruction.Create(OpCodes.Ldc_I4,(int)' '),Instruction.Create(OpCodes.Beq,eachMine),Instruction.Create(OpCodes.Ldc_I4_0),Instruction.Create(OpCodes.Ret) });
        MethodDefinition group = Method(loader,"InstantiateStarGroup");
        Instruction groupFirst = group.Body.Instructions[0];
        InsertBefore(group,groupFirst,new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Ldarg_2),
            Instruction.Create(OpCodes.Call,Hook(runtime,"Build","ViewerTouchSlide")),Instruction.Create(OpCodes.Brfalse,groupFirst),Instruction.Create(OpCodes.Ret) });
        BeforeReturns(load,() => new[] {Instruction.Create(OpCodes.Ldarg_2),Instruction.Create(OpCodes.Call,Hook(runtime,"Started","ViewerAutoplay"))});
        BeforeReturns(Method(Type("TouchDrop"),"Update"),() => new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Hook(runtime,"AfterUpdate","ViewerTouchSlide"))});
        foreach (string name in new[] {"HoldDrop","TouchHoldDrop","SlideDrop","WifiDrop"})
            BeforeReturns(Method(Type(name),"Update"),() => new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Hook(runtime,"AfterUpdate"))});
        MethodDefinition cancels = Method(Type("MultTouchHandler"),"cancelTouch");
        Instruction removes = cancels.Body.Instructions[0];
        InsertBefore(cancels,removes,new[] {Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Call,Hook(runtime,"IsRegistered")),Instruction.Create(OpCodes.Brtrue,removes),Instruction.Create(OpCodes.Ret)});
        TypeDefinition counter = Type("ObjectCounter");
        MethodDefinition numbers = Method(counter,"UpdateMainOutput"), list = Method(counter,"UpdateSideOutput");
        InsertBefore(numbers,numbers.Body.Instructions.First(i => i.OpCode == OpCodes.Stloc_0),new[] {Instruction.Create(OpCodes.Call,Hook(runtime,"Combo","ViewerAutoplay"))});
        InsertBefore(list,list.Body.Instructions.First(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "set_text"),new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Hook(runtime,"Table","ViewerAutoplay")) });
        // Notes end with the effect of a touch. The texts next to the buttons stay.
        foreach (Instruction call in Method(Type("NoteEffectManager"),"PlayEffect").Body.Instructions.Where(i => i.OpCode == OpCodes.Callvirt).ToArray())
        {
            MethodDefinition effect = Method(Type("NoteEffectManager"),"PlayEffect");
            if (((MethodReference)call.Operand).Name == "SetActive")
            {
                call.OpCode = OpCodes.Call;
                call.Operand = Hook(runtime,"PlayButtonEffect");
            }
            else if (effect.Body.Instructions.TakeWhile(i => i != call).Last(i => i.OpCode == OpCodes.Ldfld).Operand.ToString().EndsWith("::tapAnimators"))
            {
                call.OpCode = OpCodes.Pop;
                call.Operand = null;
                InsertBefore(effect,call.Next,new[] {Instruction.Create(OpCodes.Pop)});
            }
        }
        // ALL PERFECT stopped the recording when it was over. An export has its own end, and a stop cancels it.
        Instruction stops = Method(Type("DestroySelf"),"Update").Body.Instructions.Single(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "StopRecording");
        stops.OpCode = OpCodes.Pop;
        stops.Operand = null;
        MethodDefinition perfect = Method(Type("PlayAllPerfect"),"Update");
        Instruction shows = perfect.Body.Instructions.Last(i => i.OpCode == OpCodes.Brfalse || i.OpCode == OpCodes.Brfalse_S);
        InsertBefore(perfect,shows.Next,new[] {Instruction.Create(OpCodes.Call,Hook(runtime,"AnyMiss","ViewerAutoplay")),Instruction.Create(OpCodes.Brtrue,(Instruction)shows.Operand)});
        // Carry independent head and path flags through the existing slide splitter.
        MethodDefinition copy = AllTypes().SelectMany(t => t.Methods).Single(m => m.Name.Contains("<InstantiateStarGroup>b__") && m.HasBody && m.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).Name == "isSlideBreak"));
        FieldReference source = (FieldReference)copy.Body.Instructions.First(i => i.OpCode == OpCodes.Ldfld && ((FieldReference)i.Operand).Name == "note").Operand;
        BeforeReturns(copy,() => new[] {"isMine","isSlideMine"}.SelectMany(name => new[] {
            Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldfld,source),
            Instruction.Create(OpCodes.Ldfld,Field(Note,name)),Instruction.Create(OpCodes.Stfld,Field(Note,name)) }).ToArray());

        foreach (string name in new[] {"InstantiateStar","InstantiateWifi"})
        {
            MethodDefinition instantiate = Method(loader,name);
            VariableDefinition head = instantiate.Body.Variables.Single(v => v.VariableType.Name == "StarDrop");
            VariableDefinition path = instantiate.Body.Variables.Single(v => v.VariableType.Name == (name == "InstantiateStar" ? "SlideDrop" : "WifiDrop"));
            BeforeReturns(instantiate,() => new[] {
                Instruction.Create(OpCodes.Ldloc,head),Instruction.Create(OpCodes.Ldloc,path),Instruction.Create(OpCodes.Ldarg_2),Instruction.Create(OpCodes.Call,Hook(runtime,"ConfigureSlide")) });
        }

        foreach (string name in new[] {"TapDrop","StarDrop","HoldDrop","TouchDrop","TouchHoldDrop","SlideDrop","WifiDrop"})
        {
            TypeDefinition drop = Type(name);
            BeforeReturns(Method(drop,"Start"),() => new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Hook(runtime,"AfterStart"))});
            MethodDefinition update = Method(drop,"Update");
            Instruction first = update.Body.Instructions[0];
            InsertBefore(update,first,new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Hook(runtime,"BeforeUpdate")),Instruction.Create(OpCodes.Brfalse,first),Instruction.Create(OpCodes.Ret)});
        }
        MethodDefinition eachUpdate = Method(Type("EachLineDrop"),"Update");
        InsertBefore(eachUpdate,eachUpdate.Body.Instructions[0],new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Hook(runtime,"ShowEachLine"))});
        TypeDefinition request = Type("EditRequestjson");
        FieldDefinition outside = new FieldDefinition("backgroundCoverOutside",FieldAttributes.Public,Module.TypeSystem.Single);
        request.Fields.Add(outside);
        FieldDefinition fill = Flag(request,"videoFillsWindow");
        MethodDefinition start = Method(Type("BGManager"),"Start");
        InsertBefore(start,start.Body.Instructions[0],new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Call,Hook(runtime,"Attach","ViewerBackground"))});
        MethodDefinition video = Method(Type("BGManager"),"loadVideo");
        Instruction opens = video.Body.Instructions[0];
        InsertBefore(video,opens,new[] {Instruction.Create(OpCodes.Call,Hook(runtime,"SkipsVideo","ViewerBackground")),Instruction.Create(OpCodes.Brfalse,opens),Instruction.Create(OpCodes.Ret)});
        // Only Start, OpStart and Record set the cover color; the other requests do not carry these settings.
        MethodDefinition handle = Method(Type("HttpHandler"),"Update");
        VariableDefinition data = handle.Body.Variables.Single(v => v.VariableType == request);
        Instruction[] covers = handle.Body.Instructions.Where(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "set_color").ToArray();
        if (covers.Length != 3) throw new InvalidOperationException("Unexpected viewer request handler.");
        foreach (Instruction cover in covers)
            InsertBefore(handle,cover.Next,new[] {
                Instruction.Create(OpCodes.Ldloc,data),Instruction.Create(OpCodes.Ldfld,Field(request,"backgroundCover")),
                Instruction.Create(OpCodes.Ldloc,data),Instruction.Create(OpCodes.Ldfld,outside),
                Instruction.Create(OpCodes.Ldloc,data),Instruction.Create(OpCodes.Ldfld,fill),
                Instruction.Create(OpCodes.Call,Hook(runtime,"Apply","ViewerBackground")) });
        // A part of the song also needs the notes shortly before it. The last of the three is Record.
        Instruction[] loads = handle.Body.Instructions.Where(i => i.Operand is MethodReference && ((MethodReference)i.Operand).Name == "LoadJson").ToArray();
        if (loads.Length != 3) throw new InvalidOperationException("Unexpected viewer request handler.");
        InsertBefore(handle,loads[2],new[] {Instruction.Create(OpCodes.Call,Hook(runtime,"LoadFrom","ViewerExport"))});
        MethodDefinition record = Method(Type("ScreenRecorder"),"StartRecording"), stop = Method(record.DeclaringType,"StopRecording");
        record.Body = new MethodBody(record);
        stop.Body = new MethodBody(stop);
        foreach (Instruction i in new[] {Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldarg_1),Instruction.Create(OpCodes.Call,Hook(runtime,"Begin","ViewerExport")),Instruction.Create(OpCodes.Ret)}) record.Body.Instructions.Add(i);
        foreach (Instruction i in new[] {Instruction.Create(OpCodes.Call,Hook(runtime,"Stop","ViewerExport")),Instruction.Create(OpCodes.Ret)}) stop.Body.Instructions.Add(i);
        FieldDefinition waiting = Field(handle.DeclaringType,"request");
        Instruction answer = handle.Body.Instructions.Last(i => i.OpCode == OpCodes.Stfld && ((FieldReference)i.Operand).Name == waiting.Name);
        answer.Previous.OpCode = OpCodes.Ldflda;
        answer.Previous.Operand = waiting;
        answer.OpCode = OpCodes.Call;
        answer.Operand = Hook(runtime,"Answer","ViewerScrub");
        Instruction ordinary = handle.Body.Instructions[0];
        InsertBefore(handle,ordinary,new[] {
            Instruction.Create(OpCodes.Ldarg_0),Instruction.Create(OpCodes.Ldflda,waiting),Instruction.Create(OpCodes.Call,Hook(runtime,"Handle","ViewerScrub")),
            Instruction.Create(OpCodes.Brfalse,ordinary),Instruction.Create(OpCodes.Ret) });
        MethodDefinition listen = Method(handle.DeclaringType,"httpListen");
        Instruction again = listen.Body.Instructions.Single(i => i.OpCode.Name.StartsWith("brtrue") && i.Previous.Operand is MethodReference && ((MethodReference)i.Previous.Operand).Name == "op_Inequality");
        Instruction pause = Instruction.Create(OpCodes.Call,Hook(runtime,"Wait","ViewerScrub"));
        InsertBefore(listen,(Instruction)again.Operand,new[] {pause});
        again.Operand = pause;
        Instruction hello = listen.Body.Instructions.Single(i => "Hello!!!".Equals(i.Operand));
        hello.OpCode = OpCodes.Call;
        hello.Operand = Hook(runtime,"Reply","ViewerExport");
        ExpandBranches();
        Module.Write(filename);
    }

    private static int Main(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("Usage: PatchMajdata.exe original-folder output-folder MineRuntime.dll");
        DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(args[0]);
        resolver.AddSearchDirectory(Path.Combine(args[0],"MajdataView_Data","Managed"));
        ReaderParameters reader = new ReaderParameters { AssemblyResolver = resolver, InMemory = true };
        using (ModuleDefinition editor = ModuleDefinition.ReadModule(Path.Combine(args[0],"MajdataEdit.dll"),reader))
        using (ModuleDefinition preview = ModuleDefinition.ReadModule(Path.Combine(args[1],"MajdataPreview.dll"),reader))
        {
            Module = editor;
            PatchEditor(Path.Combine(args[1],"MajdataEdit.dll"),preview);
        }
        using (ModuleDefinition view = ModuleDefinition.ReadModule(Path.Combine(args[0],"MajdataView_Data","Managed","Assembly-CSharp.dll"),reader))
        using (ModuleDefinition runtime = ModuleDefinition.ReadModule(args[2],reader))
        {
            Module = view;
            PatchViewer(Path.Combine(args[1],"MajdataView_Data","Managed","Assembly-CSharp.dll"),runtime);
        }
        Console.WriteLine("Built maidit-k v" + Version + " with mine support and slide chain preview.");
        return 0;
    }
}
