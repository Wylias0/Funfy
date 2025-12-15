using System;

namespace App;

public class Phone
{
    public string Name{get;set;}
    public string Price{get;set;}

    public override string ToString()
    {
        return $"Смартфон {this.Name}; цена: {this.Price}";
    }
}