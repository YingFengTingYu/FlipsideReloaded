import com.jpexs.decompiler.flash.SWF;
import com.jpexs.decompiler.flash.abc.avm2.parser.script.ActionScript3Parser;
import com.jpexs.decompiler.flash.configuration.Configuration;
import com.jpexs.decompiler.flash.tags.DoABC2Tag;
import com.jpexs.decompiler.flash.tags.FileAttributesTag;
import com.jpexs.decompiler.flash.tags.ShowFrameTag;
import com.jpexs.decompiler.flash.tags.ScriptLimitsTag;
import com.jpexs.decompiler.flash.tags.SymbolClassTag;
import com.jpexs.decompiler.flash.types.RECT;
import java.nio.file.Files;
import java.nio.file.Path;

class MakeFlashProbe {
    public static void main(String[] args) throws Exception {
        if (args.length != 3) {
            throw new IllegalArgumentException("Usage: MakeFlashProbe playerglobal.swc FlashProbe.as probe.swf");
        }
        Configuration.playerLibLocation.set(args[0]);
        SWF.initPlayer();
        var swf = new SWF();
        swf.version = 19;
        swf.frameRate = 25;
        swf.frameCount = 1;
        swf.displayRect = new RECT(0, 550 * 20, 0, 400 * 20);
        var flags = new FileAttributesTag(swf);
        flags.actionScript3 = true;
        flags.useNetwork = false;
        swf.addTag(flags);
        var limits = new ScriptLimitsTag(swf);
        limits.maxRecursionDepth = 256;
        limits.scriptTimeoutSeconds = 120;
        swf.addTag(limits);
        var script = new DoABC2Tag(swf);
        var abc = script.getABC();
        var indexing = swf.getAbcIndex();
        indexing.selectAbc(abc);
        ActionScript3Parser.compile(Files.readString(Path.of(args[1])), abc, indexing, "FlashProbe.as", 0, 0, false, "FlashProbe");
        swf.addTag(script);
        var linkage = new SymbolClassTag(swf);
        linkage.tags.add(0);
        linkage.names.add("FlashProbe");
        swf.addTag(linkage);
        swf.addTag(new ShowFrameTag(swf));
        try (var target = Files.newOutputStream(Path.of(args[2]))) {
            swf.saveTo(target);
        }
    }
}
