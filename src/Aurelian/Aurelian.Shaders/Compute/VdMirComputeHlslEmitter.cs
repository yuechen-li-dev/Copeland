using System.Text;
using Copeland.TS.Gpu.VdMir;
using Aurelian.Shaders.Language.VdMir.Emission.Hlsl;

namespace Aurelian.Shaders.Compute;

public static partial class VdMirComputeHlslEmitter
{
    public static string Emit(VdMirComputeModule module) => Emit(module, pushConstantRecord: null);

    internal static string Emit(VdMirComputeModule module, (int Set, int Binding)? pushConstantRecord)
    {
        ArgumentNullException.ThrowIfNull(module);
        if (!module.Success || module.EntryPoint is null)
        {
            throw new InvalidOperationException("Only a successfully bound compute M1 VD-MIR module can be emitted.");
        }

        var builder = new StringBuilder();
        builder.AppendLine($"// Generated from canonical VD-MIR {module.FeatureLevel}. Do not edit.");
        builder.AppendLine();
        VdMirAggregateHlslEmitter.Emit(builder, module.Enums, module.ValueTypes);
        foreach (var shared in module.WorkgroupArrays ?? [])
        {
            builder.AppendLine($"groupshared {MapType(shared.ElementType, module)} {LocalName(shared.Name)}[{shared.Count}];");
        }
        bool emittedPushConstant = false;
        foreach (VdMirResource resource in module.Resources)
        {
            if (pushConstantRecord == (resource.Set, resource.Binding))
            {
                EmitPushConstantRecord(builder, module, resource);
                emittedPushConstant = true;
                continue;
            }
            string resourceType;
            if (resource.ElementType == "acceleration_structure")
            {
                resourceType = "RaytracingAccelerationStructure";
            }
            else if (resource.ElementType is "Texture2D<float4>" or "Texture2D<uint2>" or "Sampler")
            {
                resourceType = resource.ElementType == "Sampler" ? "SamplerState" : resource.ElementType;
            }
            else if (resource.Access == VdMirResourceAccess.Readonly)
            {
                resourceType = ResourceType(resource.ElementType, VdMirResourceAccess.Readonly);
            }
            else
            {
                resourceType = ResourceType(resource.ElementType, VdMirResourceAccess.Readwrite);
            }
            string suffix = resource.DescriptorCount is { } count ? $"[{count}]" : "";
            builder.AppendLine($"[[vk::binding({resource.Binding}, {resource.Set})]] {resourceType} {resource.Name}{suffix};");
        }
        if (pushConstantRecord is not null && !emittedPushConstant)
        {
            throw new InvalidOperationException("The requested push constant record binding was not declared.");
        }
        if (module.Resources.Count > 0)
        {
            builder.AppendLine();
        }
        EmitStorageLoads(builder, module);
        if (module.FeatureLevel == "compute.cooperative.m1")
        {
            using var stream = typeof(VdMirComputeHlslEmitter).Assembly.GetManifestResourceStream("Aurelian.Shaders.CooperativeMatrix.hlsl")
                ?? throw new InvalidOperationException("Cooperative matrix intrinsic source is missing.");
            using var reader = new StreamReader(stream);
            builder.AppendLine(reader.ReadToEnd());
        }
        IReadOnlyList<VdMirFunction> functions = ResourceVariants(module);
        foreach (VdMirFunction function in functions.Where(function => function.Name != module.EntryPoint.Name))
        {
            string parameters = string.Join(", ", function.Parameters.Select(parameter =>
                ParameterType(parameter, module) + " " + LocalName(parameter.Name)));
            builder.AppendLine($"{MapType(function.ReturnType, module)} {function.Name}({parameters});");
        }
        if (module.FeatureLevel is "compute.rayquery.m2" or "compute.rayquery.m3" or "compute.rayquery.m4" or "compute.rayquery.m5")
        {
            EmitQueryHelpers(builder, module);
        }
        foreach (VdMirFunction function in functions.Where(function => function.Name != module.EntryPoint.Name))
        {
            EmitFunction(builder, function, null, module);
            builder.AppendLine();
        }

        VdMirFunction entryFunction = module.Functions.Single(function => function.Name == module.EntryPoint.Name);
        builder.AppendLine($"[numthreads({module.EntryPoint.NumThreadsX}, {module.EntryPoint.NumThreadsY}, {module.EntryPoint.NumThreadsZ})]");
        EmitFunction(builder, entryFunction, module.EntryPoint, module);
        return builder.ToString();
    }

    private static void EmitFunction(StringBuilder builder, VdMirFunction function, VdMirComputeEntryPoint? entry, VdMirComputeModule module)
    {
        string parameters = string.Join(", ", function.Parameters.Select(parameter =>
        {
            string semantic = parameter.Builtin switch
            {
                "dispatch_thread_id" => " : SV_DispatchThreadID",
                "group_id" => " : SV_GroupID",
                "group_thread_id" => " : SV_GroupThreadID",
                "group_index" => " : SV_GroupIndex",
                null => string.Empty,
                _ => throw new InvalidOperationException($"Unsupported compute builtin '{parameter.Builtin}'."),
            };
            return $"{ParameterType(parameter, module)} {LocalName(parameter.Name)}{semantic}";
        }));
        builder.AppendLine($"{MapType(function.ReturnType, module)} {function.Name}({parameters})");
        builder.AppendLine("{");
        foreach (VdMirStatement statement in function.Statements)
        {
            EmitStatement(builder, statement, 1, module);
        }
        builder.AppendLine("}");
    }

    private static void EmitStatement(StringBuilder builder, VdMirStatement statement, int indentation, VdMirComputeModule module)
    {
        string prefix = new(' ', indentation * 4);
        switch (statement.Kind)
        {
            case "cooperative-matmul":
                EmitCooperativeMatMul(builder, statement, indentation);
                break;
            case "workgroup-barrier":
                builder.AppendLine(prefix + "GroupMemoryBarrierWithGroupSync();");
                break;
            case "switch":
                builder.AppendLine($"{prefix}switch ({EmitExpression(statement.Expression!)})");
                builder.AppendLine(prefix + "{");
                foreach (var arm in statement.Body ?? [])
                {
                    builder.AppendLine(arm.Kind == "default"
                        ? prefix + "    default:"
                        : $"{prefix}    case {arm.Name}u:");
                    builder.AppendLine(prefix + "    {");
                    foreach (var child in arm.Body ?? [])
                    {
                        EmitStatement(builder, child, indentation + 2, module);
                    }
                    builder.AppendLine(prefix + "        break;");
                    builder.AppendLine(prefix + "    }");
                }
                builder.AppendLine(prefix + "}");
                break;
            case "storage-store":
                EmitStorageStore(builder, statement, indentation, module);
                break;
            case "local":
                builder.AppendLine($"{prefix}{MapType(statement.Type!, module)} {LocalName(statement.Name!)} = {EmitExpression(statement.Expression!)};");
                break;
            case "assign":
            {
                VdMirExpression assignment = statement.Expression!;
                builder.AppendLine($"{prefix}{EmitExpression(assignment.Operands![0])} = {EmitExpression(assignment.Operands[1])};");
                break;
            }
            case "expression":
                builder.AppendLine($"{prefix}{EmitExpression(statement.Expression!)};");
                break;
            case "ray-query":
                var queryArguments = statement.Expression!.Operands!;
                string queryFunction = statement.Expression.Value switch
                {
                    "RayQueryTraceOccluded" => "AurelianTraceOccluded",
                    "RayQueryTraceRetained" => "AurelianTraceRetained",
                    _ => "AurelianTraceClosest",
                };
                if (queryArguments.Count == 7) queryFunction += "_" + queryArguments[6].Value;
                builder.AppendLine($"{prefix}{queryFunction}({string.Join(", ", queryArguments.Take(6).Select(EmitExpression))});");
                break;
            case "if":
                builder.AppendLine($"{prefix}if ({EmitExpression(statement.Expression!)})");
                builder.AppendLine($"{prefix}{{");
                foreach (VdMirStatement nested in statement.Body ?? [])
                {
                    EmitStatement(builder, nested, indentation + 1, module);
                }
                builder.AppendLine($"{prefix}}}");
                if (statement.ElseBody is not null)
                {
                    builder.AppendLine($"{prefix}else");
                    builder.AppendLine($"{prefix}{{");
                    foreach (VdMirStatement nested in statement.ElseBody)
                    {
                        EmitStatement(builder, nested, indentation + 1, module);
                    }
                    builder.AppendLine($"{prefix}}}");
                }
                break;
            case "return":
                if (statement.Expression is { Kind: "object" } value)
                {
                    builder.AppendLine($"{prefix}{MapType(value.Type, module)} result = ({MapType(value.Type, module)})0;");
                    for (int index = 0; index < value.Operands!.Count; index++)
                    {
                        builder.AppendLine($"{prefix}result.{value.MemberNames![index]} = {EmitExpression(value.Operands[index])};");
                    }
                    builder.AppendLine($"{prefix}return result;");
                    break;
                }
                builder.AppendLine(statement.Expression is null
                    ? $"{prefix}return;"
                    : $"{prefix}return {EmitExpression(statement.Expression)};");
                break;
            case "block":
                builder.AppendLine($"{prefix}{{");
                foreach (VdMirStatement child in statement.Body ?? [])
                {
                    EmitStatement(builder, child, indentation + 1, module);
                }
                builder.AppendLine($"{prefix}}}");
                break;
            case "bounded-loop":
                builder.AppendLine($"{prefix}{{");
                string indexName = LocalName(statement.Name!);
                string boundName = "__vts_bound_" + statement.Name;
                builder.AppendLine($"{prefix}    uint {boundName} = min({EmitExpression(statement.Expression!)}, {statement.MaximumIterations}u);");
                builder.AppendLine($"{prefix}    [loop] for (uint {indexName} = 0u; {indexName} < {boundName}; ++{indexName})");
                builder.AppendLine($"{prefix}    {{");
                foreach (var child in statement.Body ?? [])
                {
                    EmitStatement(builder, child, indentation + 2, module);
                }
                builder.AppendLine($"{prefix}    }}");
                builder.AppendLine($"{prefix}}}");
                break;
            default:
                throw new InvalidOperationException($"Unsupported compute statement '{statement.Kind}'.");
        }
    }

    private static string EmitExpression(VdMirExpression expression)
    {
        return expression.Kind switch
        {
            "name" => LocalName(expression.Value!),
            "literal" => expression.Value!,
            "field" => $"{EmitExpression(expression.Operands![0])}.{expression.Value}",
            "descriptor-index" => $"{EmitExpression(expression.Operands![0])}[{EmitExpression(expression.Operands[1])}]",
            "intrinsic" when expression.Value == "NonUniformIndex" => $"NonUniformResourceIndex({EmitExpression(expression.Operands![0])})",
            "intrinsic" when expression.Value == "SampleLevel2D" => $"{EmitExpression(expression.Operands![0])}.SampleLevel({string.Join(", ", expression.Operands.Skip(1).Select(EmitExpression))})",
            "intrinsic" when expression.Value == "LoadTexture2D" => $"{EmitExpression(expression.Operands![0])}.Load(int3({EmitExpression(expression.Operands[1])}, 0))",
            "index" => $"{EmitExpression(expression.Operands![0])}[{EmitExpression(expression.Operands[1])}]",
            "storage-load" => $"__vts_load_{(expression.Value == "word" ? "word_" : "")}{expression.Type}({EmitExpression(expression.Operands![0])}, {EmitExpression(expression.Operands[1])})",
            "binary" => $"({EmitExpression(expression.Operands![0])} {expression.Value} {EmitExpression(expression.Operands[1])})",
            "unary" => $"({expression.Value}{EmitExpression(expression.Operands![0])})",
            "intrinsic" when expression.Value == "ConvertU32ToF32" => $"float({EmitExpression(expression.Operands![0])})",
            "intrinsic" when expression.Value == "PackFloat16Pair" => $"(f32tof16({EmitExpression(expression.Operands![0])}) | (f32tof16({EmitExpression(expression.Operands[1])}) << 16))",
            "intrinsic" when expression.Value == "UnpackFloat16" => $"f16tof32({EmitExpression(expression.Operands![0])})",
            "intrinsic" when expression.Value == "Bitcast" => $"{(expression.Type == "u32" ? "asuint" : "asfloat")}({EmitExpression(expression.Operands![0])})",
            "call" => $"{CallName(expression.Value!)}({string.Join(", ", expression.Operands!.Select(EmitExpression))})",
            _ => throw new InvalidOperationException($"Unsupported compute expression '{expression.Kind}'."),
        };
    }

    private static string CallName(string name) => name switch
    {
        "Sqrt" => "sqrt",
        "Floor" => "floor",
        "RoundEven" => "round",
        "Exp" => "exp",
        "Exp2" => "exp2",
        "Sin" => "sin",
        "Cos" => "cos",
        "Pow" => "pow",
        "Log" => "log",
        "Log2" => "log2",
        "Abs" => "abs",
        "Min" => "min",
        "Max" => "max",
        "Clamp" => "clamp",
        "U32" => "uint",
        "Dot" => "dot",
        "Cross" => "cross",
        "Length" => "length",
        "Normalize" => "normalize",
        "Atan2" => "atan2",
        _ => name,
    };

    private static string LocalName(string name)
    {
        if (name is "point" or "line" or "triangle" or "lineadj" or "triangleadj"
            or "dot" or "cross" or "length" or "normalize" or "sqrt" or "log"
            or "abs" or "min" or "max" or "clamp")
        {
            return "__vts_local_" + name;
        }
        return name;
    }

    private static string MapType(string type, VdMirComputeModule module) => type switch
    {
        "void" => "void",
        "bool" => "bool",
        "u32" => "uint",
        "f32" => "float",
        "uint2" or "uint3" => type,
        "float2" or "float3" or "float4" or "Texture2D<float4>" => type,
        "Sampler" => "SamplerState",
        _ when (module.ValueTypes ?? []).Any(value => value.Name == type) => type,
        _ when (module.Enums ?? []).Any(enumeration => enumeration.Name == type || enumeration.Cases.Any(variant => variant.PayloadType == type)) => type,
        _ => throw new InvalidOperationException($"Unsupported compute type '{type}'."),
    };
}
