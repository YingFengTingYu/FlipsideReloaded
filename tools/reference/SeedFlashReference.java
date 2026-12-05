import com.jpexs.decompiler.flash.SWF;
import com.jpexs.decompiler.flash.abc.ABC;
import com.jpexs.decompiler.flash.abc.avm2.instructions.AVM2Instruction;
import com.jpexs.decompiler.flash.abc.types.MethodBody;
import com.jpexs.decompiler.flash.abc.types.traits.TraitMethodGetterSetter;
import com.jpexs.decompiler.flash.tags.ABCContainerTag;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.List;
import java.util.Set;

/** Redirects the two gameplay random calls to the test harness without recompiling the original methods. */
class SeedFlashReference {
    public static void main(String[] args) throws Exception {
        boolean trace = args.length == 3 && args[2].equals("--trace-toi");
        if (args.length != 2 && !trace) {
            throw new IllegalArgumentException("Usage: SeedFlashReference original.swf seeded-copy.swf [--trace-toi]");
        }
        var input = Path.of(args[0]).toRealPath();
        var output = Path.of(args[1]).toAbsolutePath().normalize();
        if (input.equals(output) || Files.exists(output)) {
            throw new IllegalArgumentException("Use a new filename for the seeded scratch copy.");
        }

        SWF original;
        try (var source = Files.newInputStream(input)) {
            original = new SWF(source, false);
        }
        int changes = 0, probes = 0;
        for (var tag : original.getTags()) {
            if (!(tag instanceof ABCContainerTag scripts)) continue;
            var abc = scripts.getABC();
            int changed = 0;
            for (int index = 0; index < abc.instance_info.size(); index++) {
                var type = abc.instance_info.get(index);
                String className = type.getName(abc.constants).getNameWithNamespace(Set.of(), abc, abc.constants, true).toRawString();
                if (className.equals("com.nitrome.flipside.Car")) {
                    for (var trait : type.instance_traits.traits) {
                        if (trait instanceof TraitMethodGetterSetter method) {
                            changed += redirect(abc, abc.findBody(method.method_info));
                        }
                    }
                } else if (className.equals("com.nitrome.flipside.objects.Chunks")) {
                    changed += redirect(abc, abc.findBody(type.iinit_index));
                } else if (trace && className.equals("Box2D.Collision.b2TimeOfImpact")) {
                    for (var trait : abc.class_info.get(index).static_traits.traits) {
                        if (trait instanceof TraitMethodGetterSetter method && name(abc, method.name_index).equals("TimeOfImpact")) {
                            injectToiTrace(abc, abc.findBody(method.method_info));
                            tag.setModified(true);
                            probes++;
                        }
                    }
                }
            }
            if (changed > 0) tag.setModified(true);
            changes += changed;
        }
        if (changes != 2) throw new IllegalStateException("Expected exactly two random bytecode calls, found " + changes);
        if (trace && probes != 1) throw new IllegalStateException("Expected exactly one TOI method.");
        try (var target = Files.newOutputStream(output)) {
            original.saveTo(target);
        }
        System.out.println("Redirected exactly 2 Math.random() call sites in the scratch copy.");
    }

    private static int redirect(ABC abc, MethodBody method) {
        if (method == null) return 0;

        var code = method.getCode();
        int changes = 0;
        for (int index = 1; index < code.code.size(); index++) {
            var receiver = code.code.get(index - 1);
            var call = code.code.get(index);
            if (!receiver.definition.instructionName.equals("getlex") || !call.definition.instructionName.equals("callproperty")
                || call.operands[1] != 0 || !name(abc, receiver.operands[0]).equals("Math")
                || !name(abc, call.operands[0]).equals("random")) continue;

            int probe = abc.constants.getPublicQnameId("FlashProbe", true);
            receiver.setOperand(0, probe, code, method);
            method.setCode(code);
            changes++;
        }
        return changes;
    }

    private static void injectToiTrace(ABC abc, MethodBody method) {
        var instructions = method.getCode().code;
        int index = instructions.size() - 1;
        if (!instructions.get(index).definition.instructionName.equals("returnvalue")
            || !instructions.get(index - 1).definition.instructionName.equals("getlocal"))
            throw new IllegalStateException("Unexpected time-of-impact method tail.");

        // Insert an observer ahead of the return, passing the same two shapes and computed local alpha.
        int alpha = instructions.get(index - 1).operands[0];
        int probe = abc.constants.getPublicQnameId("FlashProbe", true);
        int observer = abc.constants.getPublicQnameId("observeToi", true);
        int at = index - 1;
        method.insertInstruction(at++, new AVM2Instruction(0, 0x60, new int[]{probe}));
        method.insertInstruction(at++, new AVM2Instruction(0, 0x62, new int[]{1}));
        method.insertInstruction(at++, new AVM2Instruction(0, 0x62, new int[]{3}));
        method.insertInstruction(at++, new AVM2Instruction(0, 0x62, new int[]{alpha}));
        method.insertInstruction(at, new AVM2Instruction(0, 0x4f, new int[]{observer, 3}));
        method.max_stack = Math.max(method.max_stack, 4);
        method.setCode(method.getCode());
    }

    private static String name(ABC abc, int index) {
        return abc.constants.getMultiname(index).getName(Set.of(), abc, abc.constants, List.of(), true, false);
    }
}
