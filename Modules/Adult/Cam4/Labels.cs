using System;
using System.Collections.Generic;

namespace Cam4;

// Nhan lay tu i18n that cua cam4 (static.cam4.com/web/v2/app/i18n/com.cam4/...json)
// -> hien thi y het nhu site, khong tu che.
public static class Cam4Labels
{

    public static readonly Dictionary<string, string> Ethnicity = new(StringComparer.OrdinalIgnoreCase)
    {
        ["arab"] = "Middle Eastern",
        ["arab.arab"] = "Arab",
        ["arab.arabs"] = "Arabs",
        ["asian"] = "Asian",
        ["asians"] = "Asians",
        ["black"] = "Black / Ebony",
        ["brazilian"] = "Brazilian",
        ["caucasian"] = "White / Caucasian",
        ["desi"] = "Desi",
        ["ebony"] = "Ebony",
        ["european"] = "European",
        ["hispanic"] = "Hispanic / Latin",
        ["indian"] = "Indian",
        ["interracial"] = "Mixed",
        ["latina"] = "Latina",
        ["latinas"] = "Latinas",
        ["latino"] = "Hispanic / Latin",
        ["latino.hispanic"] = "Latin / Hispanic",
        ["mixed.race"] = "Mixed Race",
        ["native-american"] = "Native American",
        ["native_american"] = "Native American",
        ["white"] = "White",
        ["white.ts"] = "White TS",
    };

    public static readonly Dictionary<string, string> FemaleType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["babe"] = "Babe",
        ["babes"] = "Babes",
        ["domina"] = "Domina",
        ["emo"] = "Emo",
        ["femDom"] = "FemDom",
        ["femDoms"] = "FemDoms",
        ["goth"] = "Goth",
        ["goths"] = "Goths",
        ["granny"] = "Granny",
        ["mature"] = "Mature",
        ["matures"] = "Matures",
        ["milf"] = "MILF",
        ["milfs"] = "Milfs",
        ["pregnant"] = "Pregnant",
        ["pregnant.women"] = "Pregnant Women",
        ["submissive"] = "Submissive",
        ["submissives"] = "Submissives",
        ["teen"] = "Teen +18",
        ["teens"] = "Teens +18",
        ["wife"] = "Wife",
        ["wives"] = "Wives",
    };

    public static readonly Dictionary<string, string> BodyType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["above.average"] = "Above Average",
        ["athletic"] = "athletic",
        ["athletic.uppercase"] = "Athletic",
        ["average"] = "average",
        ["average.uppercase"] = "Average",
        ["large"] = "large",
        ["large.uppercase"] = "Large",
        ["morethanAverage"] = "more than average",
        ["morethanaverage"] = "more than average",
        ["slim.or.petite"] = "Slim / Petite",
        ["slimPetite"] = "slim/petite",
        ["slimpetite"] = "slim/petite",
    };

    public static readonly Dictionary<string, string> BreastSize = new(StringComparer.OrdinalIgnoreCase)
    {
        ["big"] = "Big",
        ["big.boobs"] = "Big Boobs",
        ["huge"] = "Huge",
        ["huge.boobs"] = "Huge Boobs",
        ["medium"] = "Medium",
        ["small"] = "Small",
        ["small.breasts"] = "Small Breasts",
        ["tiny"] = "Tiny",
        ["tiny.breasts"] = "Tiny Breasts",
    };

    public static readonly Dictionary<string, string> HairColor = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bald"] = "bald",
        ["black"] = "black",
        ["black.hair"] = "Black Hair",
        ["blonde"] = "blonde",
        ["blondes"] = "Blondes",
        ["brown"] = "brown",
        ["brown.hair"] = "Brown Hair",
        ["brunettes"] = " Brunettes",
        ["grey"] = "grey",
        ["other"] = "Other",
        ["other.hair.color"] = "Other Hair Color",
        ["readhead"] = "Redhead",
        ["red"] = "red",
        ["redhead"] = "Redheads",
        ["white"] = "white",
    };

    public static readonly Dictionary<string, string> HairLength = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bald"] = "bald",
        ["longx"] = "long",
        ["medium"] = "medium",
        ["shaved"] = "shaved",
        ["shortx"] = "short",
    };

    public static readonly Dictionary<string, string> BodyHair = new(StringComparer.OrdinalIgnoreCase)
    {
        ["average"] = "average",
        ["hairy"] = "hairy",
        ["harry.pussy"] = "Hairy Pussy",
        ["little"] = "little",
        ["shaved"] = "shaved",
        ["shaved.pussy"] = "Shaved Pussy",
    };

}
